// v1.4.5: "Install Mod from Link" engine — GameBanana API v11 & direct archive URL parsing,
// safe archive extraction (.zip native; .7z/.rar via 7z.exe or tar.exe), ARCropolis mod root unwrapping,
// mod type classification, character slot detection (c00-c07+), fixed-slot guardrails,
// two-phase conflict-safe ARCropolis slot remapping, FAT32 folder sanitization, and FTP/SD installation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public enum ModLinkKind
    {
        Invalid = 0,
        GameBanana = 1,
        DirectArchive = 2,
        GitHubRelease = 3,   // v1.4.6: GitHub repo / releases / tag page (needs API lookup)
        DirectFile = 4       // v1.4.6: direct standalone .nro / .ovl
    }

    public class LinkParseResult
    {
        public ModLinkKind Kind = ModLinkKind.Invalid;
        public string NormalizedUrl = "";
        public string GameBananaModId = "";
        public string SuggestedFileName = "";
        public string Error = "";
        public GitHubLinkInfo GitHub = null;   // v1.4.6
    }

    public enum ModContentType
    {
        CosmeticSkin = 0,
        MovesetGameplay = 1,
        Stage = 2,
        AudioUiOther = 3,
        SkylinePlugin = 4
    }

    public class FighterSlotInfo
    {
        public string Fighter = "";
        public string Slot = "";       // e.g. "c03"
        public int SlotIndex = 0;      // e.g. 3
        public List<string> Sources = new List<string>();

        public string Key { get { return (Fighter ?? "").ToLowerInvariant() + "|" + (Slot ?? "").ToLowerInvariant(); } }
        public string DisplayLabel { get { return Fighter + " — " + Slot; } }
    }

    public class ModAnalysis
    {
        public string ModRoot = "";
        public ModContentType ModType = ModContentType.AudioUiOther;
        public string ModTypeLabel = "Audio / UI / Other";
        public int FileCount = 0;
        public List<FighterSlotInfo> Slots = new List<FighterSlotInfo>();
        public List<string> NroFiles = new List<string>();
        public bool IsPureSkylinePlugin = false;
        public bool IsRemappable = false;
        public bool HasFixedSlotWarning = false;
        public bool AllowAdvancedOverride = false;
        public string GuardrailReason = "";
        public ModInfoToml InfoToml = null;
    }

    public class SlotRemapRequest
    {
        public string Fighter = "";
        public string FromSlot = "";
        public string ToSlot = "";

        public bool IsChange
        {
            get
            {
                return !string.IsNullOrEmpty(Fighter)
                    && !string.IsNullOrEmpty(FromSlot)
                    && !string.IsNullOrEmpty(ToSlot)
                    && !string.Equals(FromSlot.Trim(), ToSlot.Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    public class SlotRemapResult
    {
        public bool Ok = false;
        public string Error = "";
        public int RenamedDirs = 0;
        public int RenamedUiFiles = 0;
        public int RenamedAudioFiles = 0;
        public bool RewroteConfigJson = false;
        public int RenamedEffectDirs = 0;    // v1.7.2: effect/fighter/<fighter>/**/cXX directories
        public int RenamedEffectFiles = 0;   // v1.7.2: ef_<fighter>_cXX.* effect files
        public int RewroteTextFiles = 0;     // v1.7.2: .prcxml / .xmsbt plain-text slot entries
        public List<string> Warnings = new List<string>();      // v1.7.2: non-fatal warnings (e.g. raw binary slot data)
        public List<string> BinaryFiles = new List<string>();   // v1.7.2: relative paths of raw .prc/.msbt/.nro files found
        public int RewroteBinaryFiles = 0;                      // v1.7.3: .prc/.msbt files fully remapped in binary form
        public int PatchedStringFiles = 0;                      // v1.7.3: .nro/sound-bank files string-patched in place
        public List<string> Log = new List<string>();
    }

    public class ModInstallResult
    {
        public bool Ok = false;
        public bool Refused = false;
        public string Message = "";
        public string DestinationPath = "";
        public int UploadedFiles = 0;
        public int VerifiedFiles = 0;
        public List<string> Log = new List<string>();
    }

    public static class ModLinkEngine
    {
        public const string SkylinePluginsRelPath = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";

        // Test hook: replaces PushEngine.HeartbeatState(target) when non-null.
        public static Func<IPushTarget, int> HeartbeatCheckHook = null;

        static readonly string[] ArcropolisRootMarkers = new[]
        {
            "fighter", "ui", "stage", "sound", "effect", "stream;", "param",
            "camera", "assist", "item", "boss", "config.json", "info.toml"
        };

        static readonly HashSet<string> WindowsReservedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        // 1. Parse user-supplied GameBanana or direct archive link.
        public static LinkParseResult ParseInputUrl(string input)
        {
            var res = new LinkParseResult();
            string raw = (input ?? "").Trim();
            if (raw.Length == 0)
            {
                res.Error = "Please paste a GameBanana mod URL or a direct .zip / .7z / .rar link.";
                return res;
            }

            // Try GameBanana URL or raw numeric mod ID
            string gbId = GameBananaClient.ExtractModId(raw);
            if (!string.IsNullOrEmpty(gbId))
            {
                res.Kind = ModLinkKind.GameBanana;
                res.GameBananaModId = gbId;
                res.NormalizedUrl = "https://gamebanana.com/mods/" + gbId;
                return res;
            }

            // Try direct HTTP/HTTPS archive URL
            Uri uri;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                res.Error = "Unrecognized link. Paste a GameBanana URL (e.g. https://gamebanana.com/mods/123456), a GitHub repo/release URL, or a direct https://... .zip / .7z / .rar / .nro / .ovl URL.";
                return res;
            }

            // v1.4.6: GitHub repo / release pages need an API lookup; direct release asset links download directly.
            var gh = GitHubLinkEngine.ParseGitHubUrl(raw);
            if (gh.Kind == GitHubLinkKind.LatestRelease || gh.Kind == GitHubLinkKind.TaggedRelease)
            {
                res.Kind = ModLinkKind.GitHubRelease;
                res.GitHub = gh;
                res.NormalizedUrl = gh.RepoUrl;
                return res;
            }

            string path = Uri.UnescapeDataString(uri.AbsolutePath ?? "");
            string fileName = Path.GetFileName(path);
            if (string.IsNullOrEmpty(fileName)) fileName = "mod_download.zip";
            string lower = fileName.ToLowerInvariant();
            if (lower.EndsWith(".nro") || lower.EndsWith(".ovl"))
            {
                res.Kind = ModLinkKind.DirectFile;
                res.NormalizedUrl = uri.AbsoluteUri;
                res.SuggestedFileName = fileName;
                return res;
            }
            if (lower.EndsWith(".zip") || lower.EndsWith(".7z") || lower.EndsWith(".rar"))
            {
                res.Kind = ModLinkKind.DirectArchive;
                res.NormalizedUrl = uri.AbsoluteUri;
                res.SuggestedFileName = fileName;
                return res;
            }

            res.Error = "Direct links must point to a .zip, .7z, .rar, .nro, or .ovl file (or paste a GameBanana mod page or GitHub repo/release URL).";
            return res;
        }

        // 2. Download a remote file to local staging path.
        public static void DownloadFile(string url, string destPath, Action<string> progress)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            string dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (progress != null) progress("Downloading " + Path.GetFileName(destPath) + "…");
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 180000;
            req.AllowAutoRedirect = true;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            using (var fs = File.Create(destPath))
            {
                byte[] buf = new byte[65536];
                long total = resp.ContentLength;
                long readTotal = 0;
                int lastPct = -1;
                int n;
                while ((n = stream.Read(buf, 0, buf.Length)) > 0)
                {
                    fs.Write(buf, 0, n);
                    readTotal += n;
                    if (total > 0 && progress != null)
                    {
                        int pct = (int)((readTotal * 100L) / total);
                        if (pct >= lastPct + 10 || pct == 100)
                        {
                            lastPct = pct;
                            progress("Downloading… " + pct + "% (" + FormatBytes(readTotal) + " / " + FormatBytes(total) + ")");
                        }
                    }
                }
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "0 B";
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
        }

        // 3. Extract .zip natively, or .7z/.rar via 7z.exe / tar.exe if available.
        public static bool ExtractArchive(string archivePath, string destDir, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
            {
                error = "Archive file was not found on disk.";
                return false;
            }
            Directory.CreateDirectory(destDir);
            string ext = Path.GetExtension(archivePath).ToLowerInvariant();
            if (ext == ".zip")
            {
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
                            if (!target.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                                continue; // guard against zip-slip
                            if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                            {
                                Directory.CreateDirectory(target);
                            }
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

            if (ext == ".7z" || ext == ".rar")
            {
                string sevenZip = FindSevenZipExe();
                if (!string.IsNullOrEmpty(sevenZip))
                {
                    string stderr;
                    int code = RunProcess(sevenZip, "x -y \"-o" + destDir + "\" \"" + archivePath + "\"", out stderr);
                    if (code == 0) return true;
                    error = "7-Zip could not extract " + Path.GetFileName(archivePath) + " (exit " + code + "). " + (stderr ?? "").Trim();
                    return false;
                }

                string tarExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
                if (File.Exists(tarExe))
                {
                    string stderr;
                    int code = RunProcess(tarExe, "-xf \"" + archivePath + "\" -C \"" + destDir + "\"", out stderr);
                    if (code == 0 && Directory.GetFileSystemEntries(destDir).Length > 0) return true;
                }

                error = "This mod archive is a " + ext + " file, and 7-Zip (7z.exe) was not found on this PC. Install 7-Zip (https://www.7-zip.org/) or pick a .zip file from the mod's download list.";
                return false;
            }

            error = "Unsupported archive format: " + ext + ". Please use a .zip, .7z, or .rar archive.";
            return false;
        }

        static string FindSevenZipExe()
        {
            string[] candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe"),
                "7z.exe"
            };
            foreach (var c in candidates)
            {
                if (c == "7z.exe")
                {
                    string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                    foreach (var dir in pathEnv.Split(';'))
                    {
                        if (string.IsNullOrWhiteSpace(dir)) continue;
                        string full = Path.Combine(dir.Trim(), "7z.exe");
                        if (File.Exists(full)) return full;
                    }
                }
                else if (File.Exists(c)) return c;
            }
            return null;
        }

        static int RunProcess(string exe, string args, out string stderr)
        {
            stderr = "";
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    string err = p.StandardError.ReadToEnd();
                    p.WaitForExit(120000);
                    stderr = err;
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch (Exception ex)
            {
                stderr = ex.Message;
                return -1;
            }
        }

        // 4. Unwrap single wrapper folders / ultimate/mods/<ModName> to find the real ARCropolis mod root.
        public static string FindModRoot(string extractDir)
        {
            if (string.IsNullOrEmpty(extractDir) || !Directory.Exists(extractDir)) return extractDir;
            string cur = extractDir;

            for (int depth = 0; depth < 6; depth++)
            {
                // Special case: archive structured as ultimate/mods/<ModName>/...
                string ultMods = Path.Combine(cur, "ultimate", "mods");
                if (Directory.Exists(ultMods))
                {
                    var modDirs = GetRealDirs(ultMods);
                    if (modDirs.Count == 1)
                    {
                        cur = modDirs[0];
                        continue;
                    }
                }

                if (HasModRootMarker(cur)) return cur;

                var dirs = GetRealDirs(cur);
                var files = GetRealFiles(cur);
                if (dirs.Count == 1 && files.Count == 0)
                {
                    cur = dirs[0];
                    continue;
                }
                break;
            }
            return cur;
        }

        static List<string> GetRealDirs(string dir)
        {
            return Directory.GetDirectories(dir)
                .Where(d => !string.Equals(Path.GetFileName(d), "__MACOSX", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        static List<string> GetRealFiles(string dir)
        {
            return Directory.GetFiles(dir)
                .Where(f =>
                {
                    string n = Path.GetFileName(f);
                    return !string.Equals(n, ".DS_Store", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(n, "Thumbs.db", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();
        }

        static bool HasModRootMarker(string dir)
        {
            foreach (var m in ArcropolisRootMarkers)
            {
                string p = Path.Combine(dir, m);
                if (Directory.Exists(p) || File.Exists(p)) return true;
            }
            // Skyline plugin markers
            if (Directory.Exists(Path.Combine(dir, "skyline", "plugins"))) return true;
            if (Directory.Exists(Path.Combine(dir, "atmosphere", "contents", "01006A800016E000"))) return true;
            if (Directory.GetFiles(dir, "*.nro", SearchOption.TopDirectoryOnly).Length > 0) return true;
            return false;
        }

        // 5. Analyze extracted mod: classify type, detect fighter slots, evaluate fixed-slot guardrails.
        public static ModAnalysis AnalyzeMod(string modRoot)
        {
            var a = new ModAnalysis { ModRoot = modRoot ?? "" };
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot))
            {
                a.GuardrailReason = "Mod directory does not exist.";
                return a;
            }

            var allFiles = Directory.GetFiles(modRoot, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(modRoot.Length).TrimStart('\\', '/').Replace('\\', '/'))
                .Where(rel => !rel.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                    && !rel.EndsWith("/.DS_Store", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(rel, ".DS_Store", StringComparison.OrdinalIgnoreCase))
                .OrderBy(rel => rel, StringComparer.OrdinalIgnoreCase)
                .ToList();
            a.FileCount = allFiles.Count;

            string infoPath = Path.Combine(modRoot, "info.toml");
            string infoText = "";
            if (File.Exists(infoPath))
            {
                try { infoText = File.ReadAllText(infoPath, Encoding.UTF8); a.InfoToml = GameBananaClient.ParseInfoToml(infoText); }
                catch { }
            }

            string configPath = Path.Combine(modRoot, "config.json");
            string configText = "";
            if (File.Exists(configPath))
            {
                try { configText = File.ReadAllText(configPath, Encoding.UTF8); }
                catch { }
            }

            bool hasFighter = false, hasStage = false, hasUiChara = false, hasSound = false, hasUi = false;
            bool hasMovesetFiles = false, hasUiCharaDb = false;

            var slotMap = new Dictionary<string, FighterSlotInfo>(StringComparer.OrdinalIgnoreCase);
            Action<string, string, string> addSlot = (fighter, slot, source) =>
            {
                if (string.IsNullOrEmpty(fighter) || string.IsNullOrEmpty(slot)) return;
                string f = fighter.Trim().ToLowerInvariant();
                string s = slot.Trim().ToLowerInvariant();
                if (!Regex.IsMatch(s, @"^c\d{2,3}$")) return;
                int idx;
                if (!int.TryParse(s.Substring(1), out idx)) return;
                string key = f + "|" + s;
                FighterSlotInfo info;
                if (!slotMap.TryGetValue(key, out info))
                {
                    info = new FighterSlotInfo { Fighter = f, Slot = s, SlotIndex = idx };
                    slotMap[key] = info;
                }
                if (!info.Sources.Contains(source)) info.Sources.Add(source);
            };

            foreach (var rel in allFiles)
            {
                string low = rel.ToLowerInvariant();
                if (low.EndsWith(".nro")) a.NroFiles.Add(rel);
                if (low.StartsWith("fighter/")) hasFighter = true;
                if (low.StartsWith("stage/")) hasStage = true;
                if (low.StartsWith("sound/") || low.StartsWith("stream;/")) hasSound = true;
                if (low.StartsWith("ui/")) hasUi = true;

                if (low.EndsWith("ui_chara_db.prcxml") || low.EndsWith("ui_chara_db.prc"))
                    hasUiCharaDb = true;

                if (low.StartsWith("param/") || low.Contains("fighter_param") || low.EndsWith("vl.prc")
                    || low.Contains("/script/") || low.EndsWith(".acmd"))
                    hasMovesetFiles = true;

                // Fighter slot folders: fighter/<fighter>/<sub...>/c0X/...
                var mFighter = Regex.Match(low, @"^fighter/([^/]+)/.+?/(c\d{2,3})(?:/|$)");
                if (mFighter.Success)
                {
                    addSlot(mFighter.Groups[1].Value, mFighter.Groups[2].Value, "fighter/");
                }

                // UI portraits: ui/replace[_patch]/chara/chara_X/chara_X_<fighter>_0Y.(bntx|nutexb)
                var mUi = Regex.Match(low, @"^ui/replace(?:_patch)?/chara/chara_\d+/chara_\d+_([a-z0-9_]+)_(\d{2,3})\.(?:bntx|nutexb)$");
                if (mUi.Success)
                {
                    hasUiChara = true;
                    addSlot(mUi.Groups[1].Value, "c" + mUi.Groups[2].Value, "ui/chara");
                }

                // Per-slot audio: sound/bank/fighter/(se|vc)_<fighter>_c0X.*
                var mSnd = Regex.Match(low, @"^sound/bank/fighter/(?:se|vc)_([a-z0-9_]+)_(c\d{2,3})(?:\+[a-z_]+)?\.");
                if (mSnd.Success)
                {
                    string sndFighter = mSnd.Groups[1].Value;
                    if (sndFighter.EndsWith("_cheer")) sndFighter = sndFighter.Substring(0, sndFighter.Length - 6);
                    addSlot(sndFighter, mSnd.Groups[2].Value, "sound/");
                }
            }

            // Also scan config.json for slot references
            if (configText.Length > 0)
            {
                string normCfg = configText.Replace("\\/", "/");
                foreach (Match m in Regex.Matches(normCfg, @"fighter/([^/""\s]+)/[^""]*?/(c\d{2,3})(?:/|""|$)", RegexOptions.IgnoreCase))
                    addSlot(m.Groups[1].Value, m.Groups[2].Value, "config.json");
                foreach (Match m in Regex.Matches(normCfg, @"chara_\d+_([a-z0-9_]+)_(\d{2,3})\.(?:bntx|nutexb)", RegexOptions.IgnoreCase))
                    addSlot(m.Groups[1].Value, "c" + m.Groups[2].Value, "config.json");
            }

            a.Slots = slotMap.Values
                .OrderBy(s => s.Fighter, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.SlotIndex)
                .ToList();

            // Classify mod type
            bool hasArcContent = hasFighter || hasStage || hasUi || hasSound || hasMovesetFiles || File.Exists(configPath);
            if (a.NroFiles.Count > 0 && !hasArcContent)
            {
                a.ModType = ModContentType.SkylinePlugin;
                a.ModTypeLabel = "Skyline Plugin (.nro)";
                a.IsPureSkylinePlugin = true;
            }
            else if (a.NroFiles.Count > 0 || hasMovesetFiles)
            {
                a.ModType = ModContentType.MovesetGameplay;
                a.ModTypeLabel = "Moveset / Gameplay";
            }
            else if (hasFighter || hasUiChara || a.Slots.Count > 0)
            {
                a.ModType = ModContentType.CosmeticSkin;
                a.ModTypeLabel = "Cosmetic / Character Skin";
            }
            else if (hasStage)
            {
                a.ModType = ModContentType.Stage;
                a.ModTypeLabel = "Stage";
            }
            else
            {
                a.ModType = ModContentType.AudioUiOther;
                a.ModTypeLabel = "Audio / UI / Other";
            }

            // Evaluate fixed-slot / non-remappable guardrails
            if (a.Slots.Count == 0)
            {
                a.IsRemappable = false;
                a.HasFixedSlotWarning = false;
                a.AllowAdvancedOverride = false;
                a.GuardrailReason = a.IsPureSkylinePlugin
                    ? "Pure Skyline plugin (.nro) — installs to skyline/plugins/ (no character slots to remap)."
                    : "No standard c00–c07 character slots detected in this mod.";
                return a;
            }

            var warnings = new List<string>();
            bool blockOverride = false;
            if (a.NroFiles.Count > 0)
            {
                warnings.Add("contains .nro Skyline plugin code that may hardcode character slots");
                blockOverride = true;
            }
            if (hasUiCharaDb)
            {
                warnings.Add("contains ui_chara_db.prcxml / .prc slot table entries");
            }
            if (hasMovesetFiles)
            {
                warnings.Add("contains moveset / gameplay parameter files (param/ or vl.prc)");
            }
            if (HasFixedSlotHint(infoText) || HasFixedSlotHint(configText))
            {
                warnings.Add("info.toml / config.json indicates fixed-slot dependencies");
            }
            bool hasExtraSlots = a.Slots.Any(s => s.SlotIndex >= 8);
            if (hasExtraSlots && configText.IndexOf("share-to-added", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                warnings.Add("uses added slots (c08+) with share-to-added in config.json");
            }

            if (warnings.Count > 0)
            {
                a.HasFixedSlotWarning = true;
                a.IsRemappable = false;
                a.AllowAdvancedOverride = !blockOverride;
                a.GuardrailReason = "Fixed-slot / Moveset warning: " + string.Join("; ", warnings.ToArray()) + ". Keeping original slots is recommended.";
            }
            else
            {
                a.IsRemappable = true;
                a.HasFixedSlotWarning = false;
                a.AllowAdvancedOverride = false;
                a.GuardrailReason = "";
            }

            return a;
        }

        static bool HasFixedSlotHint(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return Regex.IsMatch(text, @"fixed[\s_-]?slot|do\s+not\s+(?:move|remap)|must\s+be\s+(?:on|over)\s+c0\d|slot[\s_-]?locked|only\s+works\s+on\s+c0\d", RegexOptions.IgnoreCase);
        }

        // 6. Validate remapping requests (no duplicate target slots for the same fighter).
        public static bool ValidateRemaps(List<FighterSlotInfo> detected, List<SlotRemapRequest> requests, out string error)
        {
            error = "";
            if (detected == null || detected.Count == 0) return true;

            var reqMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (requests != null)
            {
                foreach (var r in requests)
                {
                    if (r == null || string.IsNullOrEmpty(r.Fighter) || string.IsNullOrEmpty(r.FromSlot) || string.IsNullOrEmpty(r.ToSlot))
                        continue;
                    string fromS = r.FromSlot.Trim().ToLowerInvariant();
                    string toS = r.ToSlot.Trim().ToLowerInvariant();
                    if (!Regex.IsMatch(fromS, @"^c\d{2,3}$") || !Regex.IsMatch(toS, @"^c\d{2,3}$"))
                    {
                        error = "Invalid slot format (" + r.FromSlot + " -> " + r.ToSlot + "). Expected c00–c07.";
                        return false;
                    }
                    reqMap[r.Fighter.Trim().ToLowerInvariant() + "|" + fromS] = toS;
                }
            }

            var usedTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in detected)
            {
                string f = d.Fighter.ToLowerInvariant();
                string fromS = d.Slot.ToLowerInvariant();
                string toS;
                if (!reqMap.TryGetValue(f + "|" + fromS, out toS)) toS = fromS;
                string targetKey = f + "|" + toS;
                string prevFrom;
                if (usedTargets.TryGetValue(targetKey, out prevFrom))
                {
                    error = "Duplicate target slot for " + d.Fighter + ": both " + prevFrom + " and " + fromS + " map to " + toS + ".";
                    return false;
                }
                usedTargets[targetKey] = fromS;
            }
            return true;
        }

        // 7. Pure, deterministic, conflict-safe two-phase ARCropolis character slot remapper.
        // Handles swaps like c02 <-> c03 cleanly without collisions. Never modifies .nro files or unrelated fighters.
        // v1.7.2: deeper swaps — effect folders/files, plain-text .prcxml/.xmsbt slot entries and
        // config.json effect references are remapped too, and raw binary .prc/.msbt/.nro files
        // (which may hardcode the original slot) surface a clear warning instead of failing.
        // v1.7.16: mods also ship content under packaging roots (prebuilt;/, stream;/,
        // ultimate/mods/<name>/, atmosphere/contents/<title>/romfs/, romfs/). Run the
        // remapper at every content root so e.g. prebuilt;/movie/fighter/edge/c01 moves too.
        public static List<string> FindContentRootsV1716(string modRoot)
        {
            var roots = new List<string>();
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot)) return roots;
            roots.Add(modRoot);
            try
            {
                foreach (var d in Directory.GetDirectories(modRoot, "*", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileName(d);
                    string rel = d.Substring(modRoot.Length).TrimStart('\\', '/').Replace('\\', '/');
                    int depth = rel.Split('/').Length;
                    bool isRoot = name.Equals("prebuilt;", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("stream;", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("romfs", StringComparison.OrdinalIgnoreCase)
                        || (depth == 3 && rel.StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase));
                    if (isRoot && !roots.Contains(d)) roots.Add(d);
                }
            }
            catch { }
            return roots;
        }

        public static SlotRemapResult ApplySlotRemaps(string modRoot, List<SlotRemapRequest> requests, Action<string> progress = null)
        {
            var roots = FindContentRootsV1716(modRoot);
            if (roots.Count <= 1) return ApplySlotRemapsCore(modRoot, requests, progress);
            var merged = new SlotRemapResult { Ok = true };
            foreach (var root in roots)
            {
                // Each file is processed exactly once, by its own (deepest) root:
                // recursive phases skip nested roots (prevents swap-back on c01<->c03).
                var nested = roots.Where(o => o.Length > root.Length
                    && o.StartsWith(root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList();
                var r = ApplySlotRemapsCore(root, requests, progress, nested);
                merged.RenamedDirs += r.RenamedDirs;
                merged.RenamedUiFiles += r.RenamedUiFiles;
                merged.RenamedAudioFiles += r.RenamedAudioFiles;
                merged.RewroteConfigJson = merged.RewroteConfigJson || r.RewroteConfigJson;
                merged.RenamedEffectDirs += r.RenamedEffectDirs;
                merged.RenamedEffectFiles += r.RenamedEffectFiles;
                merged.RewroteTextFiles += r.RewroteTextFiles;
                merged.RewroteBinaryFiles += r.RewroteBinaryFiles;
                merged.PatchedStringFiles += r.PatchedStringFiles;
                merged.Warnings.AddRange(r.Warnings);
                merged.BinaryFiles.AddRange(r.BinaryFiles);
                merged.Log.AddRange(r.Log);
                if (!r.Ok)
                {
                    merged.Ok = false;
                    merged.Error = r.Error;
                }
            }
            return merged;
        }

        static SlotRemapResult ApplySlotRemapsCore(string modRoot, List<SlotRemapRequest> requests, Action<string> progress = null, List<string> excludeRoots = null)
        {
            var res = new SlotRemapResult();
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot))
            {
                res.Error = "Mod staging folder does not exist.";
                return res;
            }

            var active = (requests ?? new List<SlotRemapRequest>())
                .Where(r => r != null && r.IsChange)
                .Select(r => new SlotRemapRequest
                {
                    Fighter = r.Fighter.Trim().ToLowerInvariant(),
                    FromSlot = r.FromSlot.Trim().ToLowerInvariant(),
                    ToSlot = r.ToSlot.Trim().ToLowerInvariant()
                })
                .ToList();

            if (active.Count == 0)
            {
                res.Ok = true;
                res.Log.Add("No slot changes requested; keeping original slots.");
                return res;
            }

            // Group by fighter and check target duplicates among active requests
            var byFighter = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in active)
            {
                Dictionary<string, string> fMap;
                if (!byFighter.TryGetValue(r.Fighter, out fMap))
                {
                    fMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    byFighter[r.Fighter] = fMap;
                }
                fMap[r.FromSlot] = r.ToSlot;
            }

            string tokenPrefix = "__remap_tmp_" + Guid.NewGuid().ToString("N").Substring(0, 8) + "_";
            Func<string, bool> excluded = f => excludeRoots != null && excludeRoots.Any(x =>
                f.StartsWith(x.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

            try
            {
                // ---- A. Two-phase rename of fighter/<fighter>/**/c0X directories ----
                var dirMoves = new List<KeyValuePair<string, string>>(); // (srcFull, finalFull)
                string fighterBase = Path.Combine(modRoot, "fighter");
                if (Directory.Exists(fighterBase))
                {
                    foreach (var kv in byFighter)
                    {
                        string fDir = Path.Combine(fighterBase, kv.Key);
                        if (!Directory.Exists(fDir)) continue;
                        var allDirs = Directory.GetDirectories(fDir, "*", SearchOption.AllDirectories)
                            .OrderByDescending(d => d.Length)
                            .ToList();
                        foreach (var d in allDirs)
                        {
                            string name = Path.GetFileName(d);
                            string toSlot;
                            if (kv.Value.TryGetValue(name, out toSlot))
                            {
                                string parent = Path.GetDirectoryName(d);
                                dirMoves.Add(new KeyValuePair<string, string>(d, Path.Combine(parent, toSlot)));
                            }
                        }
                    }
                }

                // v1.7.6: Kirby copy-ability slot dirs, any variant and both trees
                // (fighter/kirby/(model|motion)/copy_<fighter>_<cap|sphere|...>/cXX)
                foreach (var kv in byFighter)
                {
                    foreach (var tree in new[] { "model", "motion" })
                    {
                        string treeDir = Path.Combine(fighterBase, "kirby", tree);
                        if (!Directory.Exists(treeDir)) continue;
                        foreach (var copyDir in Directory.GetDirectories(treeDir, "copy_" + kv.Key + "_*"))
                        {
                            foreach (var d in Directory.GetDirectories(copyDir, "*", SearchOption.AllDirectories)
                                .OrderByDescending(d => d.Length))
                            {
                                string toSlot;
                                if (!kv.Value.TryGetValue(Path.GetFileName(d), out toSlot)) continue;
                                dirMoves.Add(new KeyValuePair<string, string>(d,
                                    Path.Combine(Path.GetDirectoryName(d), toSlot)));
                            }
                        }
                    }
                }

                res.RenamedDirs = ExecuteTwoPhaseDirMoves(dirMoves, tokenPrefix);
                if (res.RenamedDirs > 0) res.Log.Add("Remapped " + res.RenamedDirs + " fighter slot directory(ies).");

                if (progress != null) try { progress("Renaming slot folders…"); } catch { }
                // ---- B. Two-phase rename of UI portrait files (ui/replace[_patch]/chara/chara_*/chara_*_<fighter>_XX.(bntx|nutexb)) ----
                var uiMoves = new List<KeyValuePair<string, string>>();
                foreach (var uiSub in new[] { Path.Combine("ui", "replace", "chara"), Path.Combine("ui", "replace_patch", "chara") })
                {
                    string uiDir = Path.Combine(modRoot, uiSub);
                    if (!Directory.Exists(uiDir)) continue;
                    foreach (var file in Directory.GetFiles(uiDir, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(file);
                        var m = Regex.Match(name, @"^(chara_\d+_([a-z0-9_]+)_)(\d{2,3})(\.(?:bntx|nutexb|png|bftex|dds))$", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        string fighter = m.Groups[2].Value.ToLowerInvariant();
                        Dictionary<string, string> fMap;
                        if (!byFighter.TryGetValue(fighter, out fMap)) continue;
                        string fromSlot = "c" + m.Groups[3].Value;
                        string toSlot;
                        if (!fMap.TryGetValue(fromSlot, out toSlot)) continue;
                        string toNum = toSlot.Substring(1);
                        string newName = m.Groups[1].Value + toNum + m.Groups[4].Value;
                        uiMoves.Add(new KeyValuePair<string, string>(file, Path.Combine(Path.GetDirectoryName(file), newName)));
                    }
                }
                res.RenamedUiFiles = ExecuteTwoPhaseFileMoves(uiMoves, tokenPrefix + "ui_");
                if (res.RenamedUiFiles > 0) res.Log.Add("Remapped " + res.RenamedUiFiles + " UI portrait file(s).");

                if (progress != null) try { progress("Renaming portraits and audio…"); } catch { }
                // ---- C. Two-phase rename of per-slot audio files (sound/bank/fighter/(se|vc)_<fighter>_c0X.*) ----
                var audioMoves = new List<KeyValuePair<string, string>>();
                string soundFighterDir = Path.Combine(modRoot, "sound");
                if (Directory.Exists(soundFighterDir))
                {
                    foreach (var file in Directory.GetFiles(soundFighterDir, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(file);
                        var m = Regex.Match(name, @"^((?:se|vc)_([a-z0-9_]+)_)(c\d{2,3})((?:\+[a-z_]+)?\..+)$", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        string fighter = m.Groups[2].Value.ToLowerInvariant();
                        Dictionary<string, string> fMap;
                        if (!byFighter.TryGetValue(fighter, out fMap))
                        {
                            // v1.7.6: vc_<fighter>_cheer_cXX crowd-cheer audio
                            if (!fighter.EndsWith("_cheer")) continue;
                            if (!byFighter.TryGetValue(fighter.Substring(0, fighter.Length - 6), out fMap)) continue;
                        }
                        string fromSlot = m.Groups[3].Value.ToLowerInvariant();
                        string toSlot;
                        if (!fMap.TryGetValue(fromSlot, out toSlot)) continue;
                        string newName = m.Groups[1].Value + toSlot + m.Groups[4].Value;
                        audioMoves.Add(new KeyValuePair<string, string>(file, Path.Combine(Path.GetDirectoryName(file), newName)));
                    }
                }
                res.RenamedAudioFiles = ExecuteTwoPhaseFileMoves(audioMoves, tokenPrefix + "snd_");
                if (res.RenamedAudioFiles > 0) res.Log.Add("Remapped " + res.RenamedAudioFiles + " per-slot audio file(s).");

                // ---- C2. v1.7.8: filename _cXX token under the moved fighter's tree
                // (gray_ha_col_c01.nutexb inside the renamed slot dir, etc.) ----
                var fileTokenMoves = new List<KeyValuePair<string, string>>();
                foreach (var kv in byFighter)
                {
                    string fTree = Path.Combine(modRoot, "fighter", kv.Key);
                    if (!Directory.Exists(fTree)) continue;
                    foreach (var file in Directory.GetFiles(fTree, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(file);
                        string newName = name;
                        foreach (var slotKv in kv.Value)
                        {
                            newName = Regex.Replace(newName,
                                "(?<![A-Za-z0-9])" + Regex.Escape(slotKv.Key) + "(?![A-Za-z0-9])",
                                "__SMU_FILE_TOK_" + slotKv.Value + "__", RegexOptions.IgnoreCase);
                        }
                        if (newName == name) continue;
                        foreach (var slotKv in kv.Value)
                            newName = newName.Replace("__SMU_FILE_TOK_" + slotKv.Value + "__", slotKv.Value);
                        fileTokenMoves.Add(new KeyValuePair<string, string>(file,
                            Path.Combine(Path.GetDirectoryName(file), newName)));
                    }
                }
                int renamedFileTokens = ExecuteTwoPhaseFileMoves(fileTokenMoves, tokenPrefix + "filetok_");
                if (renamedFileTokens > 0) res.Log.Add("Remapped " + renamedFileTokens + " filename slot token(s).");

                if (progress != null) try { progress("Updating config.json…"); } catch { }
                // ---- D. Two-phase token rewrite of config.json ----
                string cfgPath = Path.Combine(modRoot, "config.json");
                if (File.Exists(cfgPath))
                {
                    string orig = File.ReadAllText(cfgPath, Encoding.UTF8);
                    string updated = RewriteConfigJson(orig, active);
                    if (!string.Equals(orig, updated, StringComparison.Ordinal))
                    {
                        File.WriteAllText(cfgPath, updated, new UTF8Encoding(false));
                        res.RewroteConfigJson = true;
                        res.Log.Add("Updated config.json slot references.");
                    }
                }

                // ---- E. v1.7.2: two-phase rename of effect files (effect/**/ef_<fighter>_c0X.*) ----
                // Runs before the effect directory renames so the collected file paths stay valid.
                var effectFileMoves = new List<KeyValuePair<string, string>>();
                string effectBase = Path.Combine(modRoot, "effect");
                if (Directory.Exists(effectBase))
                {
                    foreach (var file in Directory.GetFiles(effectBase, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(file);
                        var m = Regex.Match(name, @"^(ef_([a-z0-9_]+)_)(c\d{2,3})(\..+)$", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        string fighter = m.Groups[2].Value.ToLowerInvariant();
                        Dictionary<string, string> fMap;
                        if (!byFighter.TryGetValue(fighter, out fMap)) continue;
                        string fromSlot = m.Groups[3].Value.ToLowerInvariant();
                        string toSlot;
                        if (!fMap.TryGetValue(fromSlot, out toSlot)) continue;
                        string newName = m.Groups[1].Value + toSlot + m.Groups[4].Value;
                        effectFileMoves.Add(new KeyValuePair<string, string>(file, Path.Combine(Path.GetDirectoryName(file), newName)));
                    }
                }
                res.RenamedEffectFiles = ExecuteTwoPhaseFileMoves(effectFileMoves, tokenPrefix + "eff_");
                if (res.RenamedEffectFiles > 0) res.Log.Add("Remapped " + res.RenamedEffectFiles + " effect file(s).");

                if (progress != null) try { progress("Renaming effect and camera folders…"); } catch { }
                // ---- F. v1.7.2: two-phase rename of effect slot directories (effect/fighter/<fighter>/**/c0X) ----
                var effectDirMoves = new List<KeyValuePair<string, string>>();
                string effectFighterBase = Path.Combine(modRoot, "effect", "fighter");
                if (Directory.Exists(effectFighterBase))
                {
                    foreach (var kv in byFighter)
                    {
                        string fDir = Path.Combine(effectFighterBase, kv.Key);
                        if (!Directory.Exists(fDir)) continue;
                        var allDirs = Directory.GetDirectories(fDir, "*", SearchOption.AllDirectories)
                            .OrderByDescending(d => d.Length)
                            .ToList();
                        foreach (var d in allDirs)
                        {
                            string name = Path.GetFileName(d);
                            string toSlot;
                            if (kv.Value.TryGetValue(name, out toSlot))
                            {
                                string parent = Path.GetDirectoryName(d);
                                effectDirMoves.Add(new KeyValuePair<string, string>(d, Path.Combine(parent, toSlot)));
                            }
                        }
                    }
                }
                // v1.7.3: also _cXX-suffixed effect dirs (trail_c03, model/<effect>_c03, ...)
                if (Directory.Exists(effectFighterBase))
                {
                    foreach (var kv in byFighter)
                    {
                        string fDir = Path.Combine(effectFighterBase, kv.Key);
                        if (!Directory.Exists(fDir)) continue;
                        foreach (var d in Directory.GetDirectories(fDir, "*", SearchOption.AllDirectories)
                            .OrderByDescending(d => d.Length))
                        {
                            string name = Path.GetFileName(d);
                            var m = Regex.Match(name, @"^(.*_)(c\d{2,3})$", RegexOptions.IgnoreCase);
                            if (!m.Success) continue;
                            string toSlot;
                            if (!kv.Value.TryGetValue(m.Groups[2].Value.ToLowerInvariant(), out toSlot)) continue;
                            effectDirMoves.Add(new KeyValuePair<string, string>(d,
                                Path.Combine(Path.GetDirectoryName(d), m.Groups[1].Value + toSlot)));
                        }
                    }
                }
                res.RenamedEffectDirs = ExecuteTwoPhaseDirMoves(effectDirMoves, tokenPrefix + "effdir_");
                if (res.RenamedEffectDirs > 0) res.Log.Add("Remapped " + res.RenamedEffectDirs + " effect slot directory(ies).");

                // ---- F2. v1.7.3: camera slot directories (camera/fighter/<fighter>/**/c0X) ----
                var cameraDirMoves = new List<KeyValuePair<string, string>>();
                string cameraFighterBase = Path.Combine(modRoot, "camera", "fighter");
                if (Directory.Exists(cameraFighterBase))
                {
                    foreach (var kv in byFighter)
                    {
                        string fDir = Path.Combine(cameraFighterBase, kv.Key);
                        if (!Directory.Exists(fDir)) continue;
                        foreach (var d in Directory.GetDirectories(fDir, "*", SearchOption.AllDirectories)
                            .OrderByDescending(d => d.Length))
                        {
                            string toSlot;
                            if (!kv.Value.TryGetValue(Path.GetFileName(d), out toSlot)) continue;
                            cameraDirMoves.Add(new KeyValuePair<string, string>(d,
                                Path.Combine(Path.GetDirectoryName(d), toSlot)));
                        }
                    }
                }
                // v1.7.7: camera/<fighter>/cXX layout (no fighter/ segment)
                string cameraBase = Path.Combine(modRoot, "camera");
                if (Directory.Exists(cameraBase))
                {
                    foreach (var kv in byFighter)
                    {
                        string fDir = Path.Combine(cameraBase, kv.Key);
                        if (!Directory.Exists(fDir)) continue;
                        foreach (var d in Directory.GetDirectories(fDir, "*", SearchOption.AllDirectories)
                            .OrderByDescending(d => d.Length))
                        {
                            string toSlot;
                            if (!kv.Value.TryGetValue(Path.GetFileName(d), out toSlot)) continue;
                            cameraDirMoves.Add(new KeyValuePair<string, string>(d,
                                Path.Combine(Path.GetDirectoryName(d), toSlot)));
                        }
                    }
                }
                // v1.7.8: movie/fighter/<fighter>/**/cXX final-smash movie dirs
                string movieBase = Path.Combine(modRoot, "movie", "fighter");
                if (Directory.Exists(movieBase))
                {
                    foreach (var kv in byFighter)
                    {
                        string fDir = Path.Combine(movieBase, kv.Key);
                        if (!Directory.Exists(fDir)) continue;
                        foreach (var d in Directory.GetDirectories(fDir, "*", SearchOption.AllDirectories)
                            .OrderByDescending(d => d.Length))
                        {
                            string toSlot;
                            if (!kv.Value.TryGetValue(Path.GetFileName(d), out toSlot)) continue;
                            cameraDirMoves.Add(new KeyValuePair<string, string>(d,
                                Path.Combine(Path.GetDirectoryName(d), toSlot)));
                        }
                    }
                }
                int renamedCameraDirs = ExecuteTwoPhaseDirMoves(cameraDirMoves, tokenPrefix + "camdir_");
                if (renamedCameraDirs > 0) res.Log.Add("Remapped " + renamedCameraDirs + " camera slot directory(ies).");

                if (progress != null) try { progress("Updating name and database entries…"); } catch { }
                // ---- G. v1.7.2/v1.7.4: plain-text slot entries in .prcxml / .xmsbt ----
                // Real .xmsbt files are usually UTF-16LE with BOM; decode by BOM and
                // write back in the same encoding. .prcxml slot keys are scoped to
                // the moved fighter's entry (see RewritePrcXml).
                var unchangedSpecial = new List<string>();
                foreach (var file in Directory.GetFiles(modRoot, "*", SearchOption.AllDirectories)
                    .Where(f => !excluded(f))
                    .Where(f => f.EndsWith(".prcxml", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".xmsbt", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    byte[] raw = File.ReadAllBytes(file);
                    bool utf16 = raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE;
                    bool utf8Bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
                    string orig = utf16 ? Encoding.Unicode.GetString(raw, 2, raw.Length - 2)
                        : Encoding.UTF8.GetString(raw, utf8Bom ? 3 : 0, raw.Length - (utf8Bom ? 3 : 0));
                    string updated = file.EndsWith(".prcxml", StringComparison.OrdinalIgnoreCase)
                        ? RewritePrcXml(orig, active)
                        : RewriteSlotText(orig, active);
                    if (!string.Equals(orig, updated, StringComparison.Ordinal))
                    {
                        byte[] body = utf16 ? Encoding.Unicode.GetBytes(updated) : Encoding.UTF8.GetBytes(updated);
                        byte[] outBytes;
                        if (utf16) { outBytes = new byte[body.Length + 2]; outBytes[0] = 0xFF; outBytes[1] = 0xFE; Array.Copy(body, 0, outBytes, 2, body.Length); }
                        else if (utf8Bom) { outBytes = new byte[body.Length + 3]; outBytes[0] = 0xEF; outBytes[1] = 0xBB; outBytes[2] = 0xBF; Array.Copy(body, 0, outBytes, 3, body.Length); }
                        else outBytes = body;
                        File.WriteAllBytes(file, outBytes);
                        res.RewroteTextFiles++;
                        res.Log.Add("Updated slot references in " + RelativeModPath(modRoot, file) + ".");
                    }
                    else if (HasSlotKeyText(orig, active))
                    {
                        unchangedSpecial.Add(RelativeModPath(modRoot, file));
                    }
                }

                if (progress != null) try { progress("Remapping binary files…"); } catch { }
                // ---- H. v1.7.3: full binary remap of .prc / .msbt (no param/message editor needed) ----
                var binaryFiles = Directory.GetFiles(modRoot, "*", SearchOption.AllDirectories)
                    .Where(f => !excluded(f))
                    .Where(f =>
                    {
                        string ext = Path.GetExtension(f);
                        return ext.Equals(".prc", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".msbt", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".prcx", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".stdat", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".stprm", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".nro", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".nus3bank", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".nus3audio", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".sli", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".motdiff", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".tonelabel", StringComparison.OrdinalIgnoreCase)
                            || ext.Equals(".patch3audio", StringComparison.OrdinalIgnoreCase);
                    })
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var unresolved = new List<string>();
                foreach (var file in binaryFiles)
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    string rel = RelativeModPath(modRoot, file);
                    try
                    {
                        byte[] data = File.ReadAllBytes(file);
                        if (ext == ".prc" || ext == ".prcx" || ext == ".stdat" || ext == ".stprm" || ext == ".msbt")
                        {
                            int changes;
                            byte[] updated = ext != ".msbt"
                                ? BinarySlotRemap.RemapPrc(data, active, out changes)
                                : BinarySlotRemap.RemapMsbt(data, active, out changes);
                            if (updated != null)
                            {
                                File.WriteAllBytes(file, updated);
                                res.RewroteBinaryFiles++;
                                res.Log.Add("Remapped " + changes + " slot reference(s) in " + rel + ".");
                            }
                        }
                        else
                        {
                            int patched = BinarySlotRemap.PatchSlotStringsInPlace(data, active);
                            if (patched > 0)
                            {
                                File.WriteAllBytes(file, data);
                                res.PatchedStringFiles++;
                                res.Log.Add("Patched " + patched + " slot string(s) in " + rel + ".");
                            }
                            if (ext == ".nro")
                            {
                                // v1.7.8: plugins deriving slot at runtime follow the
                                // swap automatically; only warn for opaque plugins.
                                string ascii = Encoding.ASCII.GetString(data);
                                bool derives = ascii.IndexOf("singleslot", StringComparison.OrdinalIgnoreCase) >= 0
                                    || ascii.IndexOf("color_start_index", StringComparison.OrdinalIgnoreCase) >= 0
                                    || ascii.IndexOf("fighter_color", StringComparison.OrdinalIgnoreCase) >= 0
                                    || ascii.IndexOf("smashline", StringComparison.OrdinalIgnoreCase) >= 0;
                                if (!derives) unresolved.Add(rel);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        unresolved.Add(rel);
                        res.Log.Add("WARNING: could not remap " + rel + " (" + ex.Message + "); left unchanged.");
                    }
                }
                res.BinaryFiles.AddRange(binaryFiles.Select(f => RelativeModPath(modRoot, f)));
                if (unchangedSpecial.Count > 0)
                {
                    string shownSpecial = string.Join(", ", unchangedSpecial.Take(5).ToArray());
                    if (unchangedSpecial.Count > 5) shownSpecial += ", +" + (unchangedSpecial.Count - 5) + " more";
                    string specialWarning = unchangedSpecial.Count + " special file(s) mention the old slot but nothing in them could be safely remapped (entry could not be matched to the moved fighter): " + shownSpecial + ". Check those by hand.";
                    res.Warnings.Add(specialWarning);
                    res.Log.Add("WARNING: " + specialWarning);
                }
                if (unresolved.Count > 0)
                {
                    string shown = string.Join(", ", unresolved.Take(5).ToArray());
                    if (unresolved.Count > 5) shown += ", +" + (unresolved.Count - 5) + " more";
                    string warning = unresolved.Count + " file(s) may still contain compiled slot references that are not strings and could not be rewritten: " + shown + ". Everything else (folders, effects, camera, audio, config, .prc, .msbt) was remapped.";
                    res.Warnings.Add(warning);
                    res.Log.Add("WARNING: " + warning);
                }

                // v1.7.8: CSK database/*.json added-slot definitions
                string dbDir = Path.Combine(modRoot, "database");
                if (Directory.Exists(dbDir))
                {
                    foreach (var jf in Directory.GetFiles(dbDir, "*.json"))
                    {
                        string orig = File.ReadAllText(jf, Encoding.UTF8);
                        string updated = orig;
                        foreach (var r in active)
                        {
                            int fromIdx, toIdx;
                            if (!int.TryParse(r.FromSlot.Substring(1), out fromIdx)) continue;
                            if (!int.TryParse(r.ToSlot.Substring(1), out toIdx)) continue;
                            updated = Regex.Replace(updated,
                                "(\"color_start_index\"\\s*:\\s*)" + fromIdx + "\\b",
                                "${1}__SMU_CSK_" + toIdx + "__");
                        }
                        updated = Regex.Replace(updated, "__SMU_CSK_(\\d+)__", "$1");
                        if (updated != orig)
                        {
                            File.WriteAllText(jf, updated, new UTF8Encoding(false));
                            res.Log.Add("Updated color_start_index in " + RelativeModPath(modRoot, jf) + ".");
                        }
                    }
                }

                if (progress != null) try { progress("Checking for leftovers…"); } catch { }
                // v1.7.6 safety net: warn about files whose name still carries the
                // old slot for the moved fighter but were not renamed/patched.
                var leftovers = new List<string>();
                foreach (var file in Directory.GetFiles(modRoot, "*", SearchOption.AllDirectories).Where(f => !excluded(f)))
                {
                    string name = Path.GetFileName(file).ToLowerInvariant();
                    foreach (var r in active)
                    {
                        if (r.FromSlot == r.ToSlot) continue;
                        // swap pair: old slot is another request's target, so a
                        // file now carrying it is correct, not a leftover
                        if (active.Any(o => o.ToSlot == r.FromSlot && o.FromSlot != r.FromSlot)) continue;
                        if ((name.Contains(r.Fighter) || name.Contains("-for-" + r.FromSlot) || name.Contains("_for_" + r.FromSlot) || name.Contains("for" + r.FromSlot))
                            && Regex.IsMatch(name, "((?<![a-z0-9])|(?<=for))" + Regex.Escape(r.FromSlot) + "(?![a-z0-9])"))
                        {
                            leftovers.Add(RelativeModPath(modRoot, file));
                            break;
                        }
                    }
                }
                if (leftovers.Count > 0)
                {
                    leftovers.Sort(StringComparer.OrdinalIgnoreCase);
                    string shownLeft = string.Join(", ", leftovers.Take(5).ToArray());
                    if (leftovers.Count > 5) shownLeft += ", +" + (leftovers.Count - 5) + " more";
                    string leftWarning = leftovers.Count + " file(s) still have the old slot in their name and were not renamed: " + shownLeft + ". Check those by hand.";
                    res.Warnings.Add(leftWarning);
                    res.Log.Add("WARNING: " + leftWarning);
                }

                res.Ok = true;
                return res;
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Error = "Slot remapping failed: " + ex.Message;
                res.Log.Add(res.Error);
                return res;
            }
        }

        // v1.7.2: shared two-phase directory rename (fighter slot dirs + effect slot dirs).
        static int ExecuteTwoPhaseDirMoves(List<KeyValuePair<string, string>> moves, string tmpPrefix)
        {
            if (moves.Count == 0) return 0;
            var temps = new List<KeyValuePair<string, string>>();
            int idx = 0;
            foreach (var mv in moves)
            {
                string parent = Path.GetDirectoryName(mv.Key);
                string tmp = Path.Combine(parent, tmpPrefix + (idx++) + "__");
                Directory.Move(mv.Key, tmp);
                temps.Add(new KeyValuePair<string, string>(tmp, mv.Value));
            }
            int count = 0;
            foreach (var mv in temps)
            {
                if (Directory.Exists(mv.Value))
                    throw new IOException("Target directory already exists: " + mv.Value);
                Directory.Move(mv.Key, mv.Value);
                count++;
            }
            return count;
        }

        // v1.7.2: mod-root-relative path with forward slashes, for logs and warnings.
        static string RelativeModPath(string modRoot, string fullPath)
        {
            string root = Path.GetFullPath(modRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(fullPath);
            string rel = full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                ? full.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                : Path.GetFileName(full);
            return rel.Replace('\\', '/');
        }

        static int ExecuteTwoPhaseFileMoves(List<KeyValuePair<string, string>> moves, string tmpPrefix)
        {
            if (moves.Count == 0) return 0;
            var temps = new List<KeyValuePair<string, string>>();
            int idx = 0;
            foreach (var mv in moves)
            {
                string parent = Path.GetDirectoryName(mv.Key);
                string tmp = Path.Combine(parent, tmpPrefix + (idx++) + ".tmp");
                File.Move(mv.Key, tmp);
                temps.Add(new KeyValuePair<string, string>(tmp, mv.Value));
            }
            int count = 0;
            foreach (var mv in temps)
            {
                if (File.Exists(mv.Value))
                    throw new IOException("Target file already exists: " + mv.Value);
                File.Move(mv.Key, mv.Value);
                count++;
            }
            return count;
        }

        public static string RewriteConfigJson(string json, List<SlotRemapRequest> active)
        {
            if (string.IsNullOrEmpty(json) || active == null || active.Count == 0) return json;
            string result = json;
            var slotTokens = new List<KeyValuePair<string, string>>();
            var numTokens = new List<KeyValuePair<string, string>>();

            // Phase 1: replace all matched fighter+fromSlot occurrences with unique temporary tokens
            for (int i = 0; i < active.Count; i++)
            {
                var r = active[i];
                string fEsc = Regex.Escape(r.Fighter);
                string sEsc = Regex.Escape(r.FromSlot);
                string fromNum = r.FromSlot.Substring(1);
                string toNum = r.ToSlot.Substring(1);
                string slotTok = "__SMU_SLOT_TOK_" + i + "__";
                string numTok = "__SMU_NUM_TOK_" + i + "__";

                // v1.7.2: match ef_<fighter>_<cXX>. effect file references
                string effectFilePattern = @"(?<![A-Za-z0-9_])(ef_" + fEsc + @"_)" + sEsc + @"(?=[.\s""'<]|$)";
                result = Regex.Replace(result, effectFilePattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.2: match effect/fighter/<fighter>/.../<cXX>(/|\/|"|$) effect path references
                string effectPattern = @"(?<![A-Za-z0-9_])(effect(?:\\/|/)fighter(?:\\/|/)" + fEsc + @"(?:\\/|/)(?:[^""]*?(?:\\/|/))?)" + sEsc + @"(?=(?:\\/|/|""|$))";
                result = Regex.Replace(result, effectPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // Match fighter/<fighter>/<anything>/<cXX>(/|\/|"|$)
                string fighterPattern = @"(fighter(?:\\/|/)" + fEsc + @"(?:\\/|/)[^""]*?(?:\\/|/))" + sEsc + @"(?=(?:\\/|/|""|$))";
                result = Regex.Replace(result, fighterPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.4: fighter/<fighter>/cXX with no intermediate folder (new-dir-files keys)
                string directPattern = @"(fighter(?:\\/|/)" + fEsc + @"(?:\\/|/))" + sEsc + @"(?=(?:\\/|/|""|$))";
                result = Regex.Replace(result, directPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.4: Kirby copy-cap paths fighter/kirby/model/copy_<fighter>_cap/cXX
                string kirbyPattern = @"(fighter(?:\\/|/)kirby(?:\\/|/)(?:model|motion)(?:\\/|/)copy_" + fEsc + @"_[a-z]+(?:\\/|/))" + sEsc + @"(?=(?:\\/|/|""|$))";
                result = Regex.Replace(result, kirbyPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.4: _cXX path segments under effect/fighter/<fighter>/ (trail_cXX/, ...)
                string trailPattern = @"(?<![A-Za-z0-9_])(effect(?:\\/|/)fighter(?:\\/|/)" + fEsc + @"(?:\\/|/)[^""]*?_)" + sEsc + @"(?=(?:\\/|/|""|$))";
                result = Regex.Replace(result, trailPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // Match (se|vc)_<fighter>_<cXX>.
                string audioPattern = @"((?:se|vc)_" + fEsc + @"(?:_cheer)?_)" + sEsc + @"(?=[+.\s""'<]|$)";
                result = Regex.Replace(result, audioPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.7: camera/(fighter/)?<fighter>/.../<cXX> path references
                string cameraPattern = @"(?<![A-Za-z0-9_])(camera(?:\\/|/)(?:fighter(?:\\/|/))?" + fEsc + @"(?:\\/|/)(?:[^""]*?(?:\\/|/))?)" + sEsc + @"(?=(?:\\/|/|""|$))";
                result = Regex.Replace(result, cameraPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.8: filename _cXX token later in a fighter/<fighter>/ path
                // (dir segment already tokenized above, so this hits the filename)
                string fileTokPattern = @"(fighter(?:\\/|/)" + fEsc + @"(?:\\/|/)[^""]*?_)" + sEsc + @"(?=[_.\""\\/|]|$)";
                result = Regex.Replace(result, fileTokPattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.8: movie/fighter/<fighter>/.../<cXX> final-smash movie tree
                string moviePattern = @"(?<![A-Za-z0-9_])(movie(?:\\/|/)fighter(?:\\/|/)" + fEsc + @"(?:\\/|/)(?:[^""]*?(?:\\/|/))?)" + sEsc + @"(?=(?:\\/|/|""|$))";
                result = Regex.Replace(result, moviePattern, "$1" + slotTok, RegexOptions.IgnoreCase);

                // Match chara_<n>_<fighter>_<XX>.(bntx|nutexb)
                string uiPattern = @"(chara_\d+_" + fEsc + @"_)" + Regex.Escape(fromNum) + @"(?=\.(?:bntx|nutexb|png|bftex|dds))";
                result = Regex.Replace(result, uiPattern, "$1" + numTok, RegexOptions.IgnoreCase);

                slotTokens.Add(new KeyValuePair<string, string>(slotTok, r.ToSlot));
                numTokens.Add(new KeyValuePair<string, string>(numTok, toNum));
            }

            // Phase 2: substitute temporary tokens with final target slots
            foreach (var kv in slotTokens) result = result.Replace(kv.Key, kv.Value);
            foreach (var kv in numTokens) result = result.Replace(kv.Key, kv.Value);
            return result;
        }

        // v1.7.2: two-phase token rewrite of plain-text slot entries (.prcxml / .xmsbt, e.g.
        // ui_chara_db.prcxml and msg_name.xmsbt). Fighter-scoped: only the remapped fighter's
        // entries change, and swaps like c02 <-> c03 stay conflict-safe through the tokens.
        public static string RewriteSlotText(string text, List<SlotRemapRequest> active)
        {
            if (string.IsNullOrEmpty(text) || active == null || active.Count == 0) return text;
            string result = text;
            var slotTokens = new List<KeyValuePair<string, string>>();
            var numTokens = new List<KeyValuePair<string, string>>();

            // Phase 1: replace all matched fighter+fromSlot occurrences with unique temporary tokens
            for (int i = 0; i < active.Count; i++)
            {
                var r = active[i];
                string fEsc = Regex.Escape(r.Fighter);
                string sEsc = Regex.Escape(r.FromSlot);
                string fromNum = r.FromSlot.Substring(1);
                string toNum = r.ToSlot.Substring(1);
                string slotTok = "__SMU_SLOT_TOK_" + i + "__";
                string numTok = "__SMU_NUM_TOK_" + i + "__";

                // Match ef_<fighter>_<cXX>.
                result = Regex.Replace(result, @"(?<![A-Za-z0-9_])(ef_" + fEsc + @"_)" + sEsc + @"(?=[.\s""'<]|$)", "$1" + slotTok, RegexOptions.IgnoreCase);

                // Match effect/fighter/<fighter>/.../<cXX> and fighter/<fighter>/.../<cXX> path segments
                result = Regex.Replace(result, @"(?<![A-Za-z0-9_])(effect[/\\]fighter[/\\]" + fEsc + @"[/\\](?:[^""'<\r\n]*?[/\\])?)" + sEsc + @"(?=[/\\""'<\s]|$)", "$1" + slotTok, RegexOptions.IgnoreCase);
                result = Regex.Replace(result, @"(?<![A-Za-z0-9_])(fighter[/\\]" + fEsc + @"[/\\](?:[^""'<\r\n]*?[/\\])?)" + sEsc + @"(?=[/\\""'<\s]|$)", "$1" + slotTok, RegexOptions.IgnoreCase);

                // v1.7.4: nam_stage_name_<NN>_<fighter> (Boxing Ring title entries)
                result = Regex.Replace(result, @"(?<![A-Za-z0-9_])(nam_stage_name_)" + Regex.Escape(fromNum) + @"(_" + fEsc + @")(?![A-Za-z0-9_])", "$1" + numTok + "$2", RegexOptions.IgnoreCase);

                // Match nam_chr<digit>_<NN>_<fighter> (msg_name.xmsbt name entries)
                result = Regex.Replace(result, @"(?<![A-Za-z0-9_])(nam_chr\d+_)" + Regex.Escape(fromNum) + @"(_" + fEsc + @")(?![A-Za-z0-9_])", "$1" + numTok + "$2", RegexOptions.IgnoreCase);

                // Match ui_chara_<fighter>_<NN>
                result = Regex.Replace(result, @"\b(ui_chara_" + fEsc + @"_)" + Regex.Escape(fromNum) + @"\b", "$1" + numTok, RegexOptions.IgnoreCase);

                // v1.7.4: (se|vc)_<fighter>_<cXX> audio names (may end the string, e.g. in .nro)
                result = Regex.Replace(result, @"(?<![A-Za-z0-9_])((?:se|vc)_" + fEsc + @"(?:_cheer)?_)" + sEsc + @"(?=[+.\s""'<]|$)", "$1" + slotTok, RegexOptions.IgnoreCase);

                // Match <fighter>_<cXX> and <cXX>_<fighter> tokens
                result = Regex.Replace(result, @"\b(" + fEsc + @"_)" + sEsc + @"\b", "$1" + slotTok, RegexOptions.IgnoreCase);
                result = Regex.Replace(result, @"\b" + sEsc + @"(_" + fEsc + @")\b", slotTok + "$1", RegexOptions.IgnoreCase);

                slotTokens.Add(new KeyValuePair<string, string>(slotTok, r.ToSlot));
                numTokens.Add(new KeyValuePair<string, string>(numTok, toNum));
            }

            // Phase 2: substitute temporary tokens with final target slots
            foreach (var kv in slotTokens) result = result.Replace(kv.Key, kv.Value);
            foreach (var kv in numTokens) result = result.Replace(kv.Key, kv.Value);
            return result;
        }

        // v1.7.4: slot-key patterns that are NOT fighter-scoped by themselves
        // (nXX_index, characall_label_cXX, ...). Only applied inside a .prcxml
        // entry block matched to the moved fighter, or when exactly one entry
        // in the file carries them (patch-style ui_chara_db.prcxml).
        static string RewriteSlotKeys(string text, List<SlotRemapRequest> active)
        {
            string result = text;
            var tokens = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < active.Count; i++)
            {
                var r = active[i];
                string fromNum = r.FromSlot.Substring(1);
                string slotTok = "__SMU_KEY_SLOT_TOK_" + i + "__";
                string numTok = "__SMU_KEY_NUM_TOK_" + i + "__";
                result = Regex.Replace(result, @"\b(n)" + Regex.Escape(fromNum) + @"(_index)\b", "$1" + numTok + "$2", RegexOptions.IgnoreCase);
                result = Regex.Replace(result, @"\b" + Regex.Escape(r.FromSlot) + @"(_index)\b", slotTok + "$1", RegexOptions.IgnoreCase);
                result = Regex.Replace(result, @"\b(characall_label(?:_article)?_)" + Regex.Escape(r.FromSlot) + @"\b([^<]*>)(\s*vc_narration_characall_" + Regex.Escape(r.Fighter) + @"_)" + Regex.Escape(r.FromSlot) + @"\b", "$1" + slotTok + "$2$3" + slotTok, RegexOptions.IgnoreCase);
                result = Regex.Replace(result, @"\b(characall_label(?:_article)?_)" + Regex.Escape(r.FromSlot) + @"\b", "$1" + slotTok, RegexOptions.IgnoreCase);
                result = Regex.Replace(result, @"\b(ui_series_id_)" + Regex.Escape(r.FromSlot) + @"\b", "$1" + slotTok, RegexOptions.IgnoreCase);
                tokens.Add(new KeyValuePair<string, string>(slotTok, r.ToSlot));
                tokens.Add(new KeyValuePair<string, string>(numTok, r.ToSlot.Substring(1)));
            }
            foreach (var kv in tokens) result = result.Replace(kv.Key, kv.Value);
            return result;
        }

        static bool HasSlotKeyText(string text, List<SlotRemapRequest> active)
        {
            foreach (var r in active)
            {
                string num = r.FromSlot.Substring(1);
                if (Regex.IsMatch(text, @"\bn" + num + @"_index\b", RegexOptions.IgnoreCase)) return true;
                if (Regex.IsMatch(text, @"\b" + r.FromSlot + @"_index\b", RegexOptions.IgnoreCase)) return true;
                if (Regex.IsMatch(text, @"\bcharacall_label(?:_article)?_" + r.FromSlot + @"\b", RegexOptions.IgnoreCase)) return true;
                if (Regex.IsMatch(text, @"nam_(?:chr\d+|stage_name)_" + num + @"_" + Regex.Escape(r.Fighter) + @"\b", RegexOptions.IgnoreCase)) return true;
            }
            return false;
        }

        // v1.7.4: .prcxml rewrite. Fighter-scoped patterns apply everywhere;
        // slot keys apply only inside entry blocks (<struct index="N">...</struct>)
        // that mention the moved fighter, or the single block carrying slot keys
        // in a patch-style file. A full ui_chara_db with no identifiable entry
        // is left alone for slot keys (caller warns).
        public static string RewritePrcXml(string text, List<SlotRemapRequest> active)
        {
            if (string.IsNullOrEmpty(text) || active == null || active.Count == 0) return text;
            string result = RewriteSlotText(text, active);

            var blocks = new List<KeyValuePair<int, int>>(); // (start, length)
            var startMatches = Regex.Matches(result, @"<struct\s+index=""\d+""\s*>");
            foreach (Match m in startMatches)
            {
                int depth = 1;
                int pos = m.Index + m.Length;
                while (pos < result.Length && depth > 0)
                {
                    int nextOpen = result.IndexOf("<struct", pos, StringComparison.OrdinalIgnoreCase);
                    int nextClose = result.IndexOf("</struct>", pos, StringComparison.OrdinalIgnoreCase);
                    if (nextClose < 0) break;
                    if (nextOpen >= 0 && nextOpen < nextClose) { depth++; pos = nextOpen + 7; }
                    else { depth--; pos = nextClose + 9; }
                }
                if (depth == 0) blocks.Add(new KeyValuePair<int, int>(m.Index, pos - m.Index));
            }
            if (blocks.Count == 0)
            {
                // No entry blocks: patch fragment; slot keys are unambiguous.
                return RewriteSlotKeys(result, active);
            }

            var fighters = active.Select(r => r.Fighter).Distinct().ToList();
            Func<string, bool> mentionsFighter = block =>
                fighters.Any(f => Regex.IsMatch(block, @"(?<![A-Za-z0-9])" + Regex.Escape(f) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase));
            var keyBlocks = blocks.Where(b => HasSlotKeyText(result.Substring(b.Key, b.Value), active)).ToList();
            var targetBlocks = keyBlocks.Where(b => mentionsFighter(result.Substring(b.Key, b.Value))).ToList();
            if (targetBlocks.Count == 0 && keyBlocks.Count == 1) targetBlocks = keyBlocks;
            if (targetBlocks.Count == 0) return result;

            var sb = new StringBuilder();
            int cursor = 0;
            foreach (var b in targetBlocks.OrderBy(b => b.Key))
            {
                sb.Append(result, cursor, b.Key - cursor);
                sb.Append(RewriteSlotKeys(result.Substring(b.Key, b.Value), active));
                cursor = b.Key + b.Value;
            }
            sb.Append(result, cursor, result.Length - cursor);
            return sb.ToString();
        }

        // 8. Sanitize destination folder name for FAT32 / Switch SD card.
        public static string SanitizeFat32FolderName(string rawName, List<SlotRemapRequest> remaps)
        {
            string s = (rawName ?? "").Trim();
            // Strip archive extensions if someone passed a filename
            s = Regex.Replace(s, @"\.(?:zip|7z|rar)$", "", RegexOptions.IgnoreCase);
            // Replace FAT32 illegal characters and control chars
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c < 32 || c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|')
                    sb.Append('_');
                else
                    sb.Append(c);
            }
            s = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
            s = Regex.Replace(s, @"_{2,}", "_");
            s = s.Trim(' ', '.', '_');

            if (s.Length == 0) s = "SmashMod";
            if (WindowsReservedNames.Contains(s)) s = s + "_mod";

            // Append slot suffix when slots were remapped
            var changed = (remaps ?? new List<SlotRemapRequest>())
                .Where(r => r != null && r.IsChange)
                .Select(r => r.ToSlot.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            string suffix = changed.Count > 0 ? "_" + string.Join("_", changed.Take(3).ToArray()) : "";

            int maxBase = Math.Max(16, 64 - suffix.Length);
            if (s.Length > maxBase) s = s.Substring(0, maxBase).Trim(' ', '.', '_');
            if (suffix.Length > 0 && !s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                s = s + suffix;

            return s.Trim(' ', '.');
        }

        // 9. Build GameBanana auto-link mapping entry for gamebanana_mods.json.
        public static GbModMapping BuildGameBananaMapping(string destFolderName, GbModProfile profile, GbFileInfo selectedFile)
        {
            if (profile == null || string.IsNullOrEmpty(profile.ModId) || string.IsNullOrEmpty(destFolderName))
                return null;
            return new GbModMapping
            {
                Folder = destFolderName,
                ModId = profile.ModId,
                Url = !string.IsNullOrEmpty(profile.ProfileUrl) ? profile.ProfileUrl : ("https://gamebanana.com/mods/" + profile.ModId),
                Name = profile.Name ?? destFolderName,
                InstalledVersion = profile.Version ?? "",
                InstalledDateUpdated = profile.DateUpdated,
                InstalledMd5 = selectedFile != null ? (selectedFile.Md5 ?? "") : ""
            };
        }

        // 10. Install staged mod to Switch (Wi-Fi FTP or Offline SD Card) with heartbeat guard, backup, and size verification.
        public static ModInstallResult InstallStagedMod(string modRoot, string destFolderName, bool isPureSkylinePlugin, IPushTarget target, Action<string> progress)
        {
            var res = new ModInstallResult();
            Action<string> log = m => { res.Log.Add(m); if (progress != null) progress(m); };

            if (target == null)
            {
                res.Message = "Could not connect to the Switch over Wi-Fi FTP or find the selected SD card.";
                return res;
            }
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot))
            {
                res.Message = "Staged mod folder does not exist.";
                return res;
            }
            if (!isPureSkylinePlugin)
            {
                if (string.IsNullOrEmpty(destFolderName) || destFolderName.Contains("/") || destFolderName.Contains("\\") || destFolderName.Contains(".."))
                {
                    res.Message = "Invalid destination mod folder name.";
                    return res;
                }
            }

            log("Checking the Smash heartbeat guard…");
            int hb = HeartbeatCheckHook != null ? HeartbeatCheckHook(target) : PushEngine.HeartbeatState(target);
            if (hb == 1)
            {
                res.Refused = true;
                res.Message = "Install refused: Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was written.";
                log("REFUSED: Smash heartbeat is changing — Smash is running.");
                return res;
            }
            log("Smash heartbeat guard: OK.");

            try
            {
                var bk = BackupManager.Begin("install_link_" + (isPureSkylinePlugin ? "plugin" : destFolderName));
                if (bk != null) bk.Target = target.Describe();

                if (isPureSkylinePlugin)
                {
                    var nros = Directory.GetFiles(modRoot, "*.nro", SearchOption.AllDirectories)
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    if (nros.Count == 0)
                    {
                        res.Message = "No .nro plugin files found in the staged archive.";
                        BackupManager.End();
                        return res;
                    }
                    res.DestinationPath = SkylinePluginsRelPath;
                    target.MakeDir(SkylinePluginsRelPath);
                    log("Installing " + nros.Count + " Skyline plugin file(s) to sd:/" + SkylinePluginsRelPath + "/…");
                    foreach (var localFile in nros)
                    {
                        string remoteFile = SkylinePluginsRelPath + "/" + Path.GetFileName(localFile);
                        BackupManager.BeforeChange(target, remoteFile);
                        target.Put(remoteFile, localFile);
                        res.UploadedFiles++;
                        long expected = new FileInfo(localFile).Length;
                        long actual = target.Size(remoteFile);
                        if (actual == expected) res.VerifiedFiles++;
                        else log("Size mismatch on " + remoteFile + " (expected " + expected + ", got " + actual + ")");
                    }
                    res.Ok = res.UploadedFiles == nros.Count && res.VerifiedFiles == nros.Count;
                    res.Message = res.Ok
                        ? "Installed " + res.VerifiedFiles + " Skyline plugin file(s) to sd:/" + SkylinePluginsRelPath + "/ (size-verified)."
                        : "Uploaded " + res.UploadedFiles + " file(s), verified " + res.VerifiedFiles + " of " + nros.Count + ".";
                }
                else
                {
                    var files = Directory.GetFiles(modRoot, "*", SearchOption.AllDirectories)
                        .Select(f => f.Substring(modRoot.Length).TrimStart('\\', '/').Replace('\\', '/'))
                        .Where(rel => !rel.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                            && !rel.EndsWith("/.DS_Store", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(rel, ".DS_Store", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    if (files.Count == 0)
                    {
                        res.Message = "No files found inside the staged mod folder.";
                        BackupManager.End();
                        return res;
                    }

                    string remoteBase = "ultimate/mods/" + destFolderName;
                    res.DestinationPath = remoteBase;
                    target.MakeDir(remoteBase);
                    log("Installing " + files.Count + " file(s) to sd:/" + remoteBase + "/ on " + target.Describe() + "…");

                    int idx = 0;
                    foreach (var rel in files)
                    {
                        idx++;
                        string localFile = Path.Combine(modRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                        string remoteFile = remoteBase + "/" + rel;
                        int slash = remoteFile.LastIndexOf('/');
                        if (slash > 0) target.MakeDir(remoteFile.Substring(0, slash));
                        BackupManager.BeforeChange(target, remoteFile);
                        target.Put(remoteFile, localFile);
                        res.UploadedFiles++;
                        long expected = new FileInfo(localFile).Length;
                        long actual = target.Size(remoteFile);
                        if (actual == expected) res.VerifiedFiles++;
                        else log("Size mismatch on " + remoteFile + " (expected " + expected + ", got " + actual + ")");
                        if (idx % 20 == 0 || idx == files.Count)
                            log("Uploaded " + idx + " / " + files.Count + " file(s)…");
                    }

                    res.Ok = res.UploadedFiles == files.Count && res.VerifiedFiles == files.Count;
                    res.Message = res.Ok
                        ? "Installed \"" + destFolderName + "\" to sd:/" + remoteBase + "/ (" + res.VerifiedFiles + " file(s) size-verified)."
                        : "Uploaded " + res.UploadedFiles + " file(s), verified " + res.VerifiedFiles + " of " + files.Count + ".";
                }

                string bkMsg = BackupManager.End();
                if (bkMsg.Length > 0) log(bkMsg);
                log(res.Message);
                return res;
            }
            catch (Exception ex)
            {
                BackupManager.End();
                res.Ok = false;
                res.Message = "Mod install failed: " + ex.Message;
                log(res.Message);
                return res;
            }
        }
    }
}
