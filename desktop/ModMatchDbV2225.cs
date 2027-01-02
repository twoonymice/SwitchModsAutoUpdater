// v2.2.25: Shared checksum-verified mod & component matching database (GameBanana + GitHub),
// durable local cache + embedded offline snapshot, local CRC-proven learning, and opt-in anonymous sharing.
// Pure C# 5 (.NET Framework 4.x). Zero game files, zero user folder names, zero personal data, zero embedded tokens.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static partial class ModMatchDbV2225
    {
        public const string DefaultGbDbUrl = "https://raw.githubusercontent.com/twoonymice/SwitchModsMatchDB/main/mod_match_db_v1.txt.gz";
        public const string DefaultGhDbUrl = "https://raw.githubusercontent.com/twoonymice/SwitchModsMatchDB/main/github_match_db_v1.txt.gz";
        // v2.2.26: the collector submit URL comes from collector_endpoint.json in twoonymice/SwitchModsMatchDB (HTTPS only).
        public const string EmbeddedGbResource = "mod_match_db_snapshot_v1.txt.gz";
        public const string EmbeddedGhResource = "github_match_db_v1.txt.gz";

        const int RefreshHours = 24;
        const int MaxDownloadBytes = 25 * 1024 * 1024;
        const int MaxLocalFilesToHash = 12;
        const int MaxPendingShares = 200;

        // Test hooks
        public static string DirOverrideForTest;
        public static bool ForceEnableForTest;
        public static Func<string, byte[]> DownloadHookForTest;
        public static Action<string, string> SubmitHookForTest;

        public static bool Enabled { get { return ForceEnableForTest || !Program.SelfTestRunV1422; } }

        public static bool ShareOptIn
        {
            get { return UiPrefsV166.ReadBoolPublicV2223("mod_db_share_opt_in", false); }
            set { UiPrefsV166.WriteBoolPublicV2223("mod_db_share_opt_in", value); }
        }

        public static bool SharePromptShown
        {
            get { return UiPrefsV166.ReadBoolPublicV2223("mod_db_share_prompt_shown", false); }
            set { UiPrefsV166.WriteBoolPublicV2223("mod_db_share_prompt_shown", value); }
        }

        public static string StoreDir
        {
            get
            {
                string d = DirOverrideForTest ?? Path.Combine(Program.BaseDir ?? ".", "mod_db");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        static readonly HashSet<string> GenericExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".url", ".lnk", ".ini", ".json", ".toml", ".html", ".htm",
            ".pdf", ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".ico", ".svg",
            ".log", ".bak", ".tmp", ".py", ".bat", ".sh", ".ps1"
        };

        static readonly HashSet<string> GenericNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "readme", "license", "credits", "changelog", "info.toml", "config.json",
            "preview.webp", "preview.png", "preview.jpg", "thumbs.db", "desktop.ini",
            ".ds_store", "mod.json", "manifest.json"
        };

        static readonly HashSet<string> PreferredExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".nutexb", ".numdlb", ".numshb", ".numatb", ".nusktb", ".nuanmb",
            ".nus3audio", ".nus3bank", ".bntx", ".arc", ".lvd", ".prc", ".xmb",
            ".nro", ".eff", ".bfres", ".bflan", ".bflyt", ".stdat", ".stprm",
            ".msbt", ".hlpb", ".nuhlpb", ".numshexb", ".adjb", ".nufxlb", ".sli",
            ".bin", ".dat", ".mot", ".xmsbt", ".bcsv", ".byml"
        };

        public sealed class GbModInfo
        {
            public string ModId = "";
            public string Title = "";
            public string Author = "";
        }

        public sealed class GbUploadInfo
        {
            public int Idx;
            public string ModId = "";
            public string FileId = "";
            public string FileName = "";
            public string Desc = "";
            public int SigCount;
            public bool FromLocal;
        }

        sealed class GbDb
        {
            public DateTime GeneratedUtc = DateTime.MinValue;
            public Dictionary<string, GbModInfo> Mods = new Dictionary<string, GbModInfo>(StringComparer.Ordinal);
            public List<GbUploadInfo> Uploads = new List<GbUploadInfo>();
            public Dictionary<string, List<int>> SigIndex = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        }

        public sealed class GhReleaseInfo
        {
            public string Repo = "";
            public string Tag = "";
            public string Asset = "";
        }

        sealed class GhDb
        {
            public DateTime GeneratedUtc = DateTime.MinValue;
            public List<GhReleaseInfo> Releases = new List<GhReleaseInfo>();
            public Dictionary<string, List<int>> ShaIndex = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, List<int>> CrcIndex = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        }

        public sealed class SigEntry
        {
            public uint Crc32;
            public long Size;
            public string Key { get { return Crc32.ToString("x8", CultureInfo.InvariantCulture) + ":" + Size.ToString(CultureInfo.InvariantCulture); } }
        }

        static readonly object gate = new object();
        static GbDb cachedGb;
        static GhDb cachedGh;
        static string cachedDir;
        static DateTime lastRefreshAttemptUtc = DateTime.MinValue;
        static int refreshRunning;

        public static void ResetForTest()
        {
            lock (gate)
            {
                cachedGb = null;
                cachedGh = null;
                cachedDir = null;
                lastRefreshAttemptUtc = DateTime.MinValue;
            }
        }

        public static void EnsureBackgroundRefresh()
        {
            if (!Enabled) return;
            if (Program.SelfTestRunV1422 && DownloadHookForTest == null) return;
            lock (gate)
            {
                if ((DateTime.UtcNow - lastRefreshAttemptUtc).TotalHours < RefreshHours) return;
                lastRefreshAttemptUtc = DateTime.UtcNow;
            }
            if (Interlocked.CompareExchange(ref refreshRunning, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    RefreshFile(DefaultGbDbUrl, Path.Combine(StoreDir, "mod_match_db_v1.txt.gz"), true);
                    RefreshFile(DefaultGhDbUrl, Path.Combine(StoreDir, "github_match_db_v1.txt.gz"), false);
                    RefreshEndpointV2226();   // v2.2.26
                    FlushPendingSharesAsync();
                }
                catch { }
                finally { Interlocked.Exchange(ref refreshRunning, 0); }
            });
        }

        static void RefreshFile(string url, string destPath, bool isGb)
        {
            try
            {
                string etagPath = destPath + ".etag";
                string oldEtag = File.Exists(etagPath) ? File.ReadAllText(etagPath, Encoding.UTF8).Trim() : "";
                byte[] data = null;
                string newEtag = "";

                if (DownloadHookForTest != null)
                {
                    data = DownloadHookForTest(url);
                }
                else
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                    req.Timeout = 15000;
                    req.ReadWriteTimeout = 20000;
                    if (!string.IsNullOrEmpty(oldEtag) && File.Exists(destPath))
                        req.Headers["If-None-Match"] = oldEtag;
                    try
                    {
                        using (var resp = (HttpWebResponse)req.GetResponse())
                        {
                            if (resp.StatusCode == HttpStatusCode.NotModified) return;
                            newEtag = resp.Headers["ETag"] ?? "";
                            using (var rs = resp.GetResponseStream())
                            using (var ms = new MemoryStream())
                            {
                                byte[] buf = new byte[16384];
                                int n, total = 0;
                                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                                {
                                    total += n;
                                    if (total > MaxDownloadBytes) return;
                                    ms.Write(buf, 0, n);
                                }
                                data = ms.ToArray();
                            }
                        }
                    }
                    catch (WebException wex)
                    {
                        var hr = wex.Response as HttpWebResponse;
                        if (hr != null && hr.StatusCode == HttpStatusCode.NotModified) return;
                        return;
                    }
                }

                if (data == null || data.Length < 20) return;

                // Validate parseability before replacing the durable cache
                if (isGb)
                {
                    var parsed = ParseGbGzip(data);
                    if (parsed == null || parsed.Mods.Count == 0) return;
                }
                else
                {
                    var parsed = ParseGhGzip(data);
                    if (parsed == null || parsed.Releases.Count == 0) return;
                }

                string tmp = destPath + ".tmp";
                File.WriteAllBytes(tmp, data);
                if (File.Exists(destPath)) File.Delete(destPath);
                File.Move(tmp, destPath);
                if (!string.IsNullOrEmpty(newEtag))
                    try { File.WriteAllText(etagPath, newEtag, Encoding.UTF8); } catch { }

                lock (gate)
                {
                    if (isGb) cachedGb = null;
                    else cachedGh = null;
                }
            }
            catch { }
        }

        static byte[] ReadEmbeddedResource(string name)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream(name))
                {
                    // v2.2.26: fall back to the snapshot compiled into the exe.
                    if (s == null) return name == EmbeddedGbResource ? ModMatchDbSnapshotV2226.Gb() : name == EmbeddedGhResource ? ModMatchDbSnapshotV2226.Gh() : null;
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        static DateTime ParseIsoUtc(string s)
        {
            DateTime dt;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt))
                return dt;
            return DateTime.MinValue;
        }

        static GbDb ParseGbGzip(byte[] gzBytes)
        {
            if (gzBytes == null || gzBytes.Length < 10) return null;
            try
            {
                using (var ms = new MemoryStream(gzBytes))
                using (var gz = new GZipStream(ms, CompressionMode.Decompress))
                using (var sr = new StreamReader(gz, Encoding.UTF8))
                {
                    string header = sr.ReadLine();
                    if (string.IsNullOrEmpty(header) || !header.StartsWith("V\t1\t", StringComparison.Ordinal))
                        return null;
                    var hp = header.Split('\t');
                    var db = new GbDb();
                    if (hp.Length >= 3) db.GeneratedUtc = ParseIsoUtc(hp[2]);

                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length < 3) continue;
                        char tag = line[0];
                        var p = line.Split('\t');
                        if (tag == 'M' && p.Length >= 4)
                        {
                            db.Mods[p[1]] = new GbModInfo { ModId = p[1], Title = p[2], Author = p[3] };
                        }
                        else if (tag == 'U' && p.Length >= 7)
                        {
                            int idx, sc;
                            if (!int.TryParse(p[1], out idx)) continue;
                            int.TryParse(p[6], out sc);
                            while (db.Uploads.Count <= idx) db.Uploads.Add(null);
                            db.Uploads[idx] = new GbUploadInfo
                            {
                                Idx = idx, ModId = p[2], FileId = p[3], FileName = p[4], Desc = p[5], SigCount = sc
                            };
                        }
                        else if (tag == 'F' && p.Length >= 4)
                        {
                            string key = p[1].ToLowerInvariant() + ":" + p[2];
                            var idxs = new List<int>();
                            foreach (var tok in p[3].Split(','))
                            {
                                int ui;
                                if (int.TryParse(tok, out ui) && ui >= 0 && ui < db.Uploads.Count && db.Uploads[ui] != null)
                                    idxs.Add(ui);
                            }
                            if (idxs.Count > 0) db.SigIndex[key] = idxs;
                        }
                    }
                    return db;
                }
            }
            catch { return null; }
        }

        static GhDb ParseGhGzip(byte[] gzBytes)
        {
            if (gzBytes == null || gzBytes.Length < 10) return null;
            try
            {
                using (var ms = new MemoryStream(gzBytes))
                using (var gz = new GZipStream(ms, CompressionMode.Decompress))
                using (var sr = new StreamReader(gz, Encoding.UTF8))
                {
                    string header = sr.ReadLine();
                    if (string.IsNullOrEmpty(header) || !header.StartsWith("V\t1\t", StringComparison.Ordinal))
                        return null;
                    var hp = header.Split('\t');
                    var db = new GhDb();
                    if (hp.Length >= 3) db.GeneratedUtc = ParseIsoUtc(hp[2]);

                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length < 3) continue;
                        char tag = line[0];
                        var p = line.Split('\t');
                        if (tag == 'R' && p.Length >= 5)
                        {
                            int idx;
                            if (!int.TryParse(p[1], out idx)) continue;
                            while (db.Releases.Count <= idx) db.Releases.Add(null);
                            db.Releases[idx] = new GhReleaseInfo { Repo = p[2], Tag = p[3], Asset = p[4] };
                        }
                        else if (tag == 'F' && p.Length >= 6)
                        {
                            string sha = (p[1] ?? "").Trim().ToLowerInvariant();
                            string crcKey = (p[2] ?? "").Trim().ToLowerInvariant() + ":" + (p[3] ?? "").Trim() + ":" + (p[4] ?? "").Trim().ToLowerInvariant();
                            var idxs = new List<int>();
                            foreach (var tok in p[5].Split(','))
                            {
                                int ri;
                                if (int.TryParse(tok, out ri) && ri >= 0 && ri < db.Releases.Count && db.Releases[ri] != null)
                                    idxs.Add(ri);
                            }
                            if (idxs.Count == 0) continue;
                            if (sha.Length == 64)
                            {
                                List<int> list;
                                if (!db.ShaIndex.TryGetValue(sha, out list)) { list = new List<int>(); db.ShaIndex[sha] = list; }
                                foreach (var ri in idxs) if (!list.Contains(ri)) list.Add(ri);
                            }
                            List<int> clist;
                            if (!db.CrcIndex.TryGetValue(crcKey, out clist)) { clist = new List<int>(); db.CrcIndex[crcKey] = clist; }
                            foreach (var ri in idxs) if (!clist.Contains(ri)) clist.Add(ri);
                        }
                    }
                    return db;
                }
            }
            catch { return null; }
        }

        static void MergeLocalGbEntries(GbDb db)
        {
            // v2.2.27: migrate away from pre-majority-CRC local cache (v1) so poisoned 2.2.25/2.2.26 entries are dropped automatically.
            string legacyPath = Path.Combine(StoreDir, "mod_match_db_local_v1.txt");
            if (File.Exists(legacyPath)) { try { File.Delete(legacyPath); } catch { } }
            string localPath = Path.Combine(StoreDir, "mod_match_db_local_v2.txt");
            if (!File.Exists(localPath)) return;
            try
            {
                foreach (var line in File.ReadAllLines(localPath, Encoding.UTF8))
                {
                    if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                    var p = line.Split('\t');
                    // L \t modId \t title \t author \t fileId \t fileName \t crc:size,crc:size,...
                    if (p.Length < 7 || p[0] != "L") continue;
                    string mid = p[1], title = p[2], author = p[3], fid = p[4], fname = p[5];
                    if (string.IsNullOrEmpty(mid)) continue;
                    if (!db.Mods.ContainsKey(mid))
                        db.Mods[mid] = new GbModInfo { ModId = mid, Title = title, Author = author };
                    var sigKeys = p[6].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    if (sigKeys.Length == 0) continue;
                    int uidx = db.Uploads.Count;
                    db.Uploads.Add(new GbUploadInfo
                    {
                        Idx = uidx, ModId = mid, FileId = fid, FileName = fname, Desc = "", SigCount = sigKeys.Length, FromLocal = true
                    });
                    foreach (var sk in sigKeys)
                    {
                        string k = sk.Trim().ToLowerInvariant();
                        if (k.Length < 10) continue;
                        List<int> list;
                        if (!db.SigIndex.TryGetValue(k, out list)) { list = new List<int>(); db.SigIndex[k] = list; }
                        if (!list.Contains(uidx)) list.Add(uidx);
                    }
                }
            }
            catch { }
        }

        static GbDb GetGbDb()
        {
            string dir = StoreDir;
            lock (gate)
            {
                if (cachedGb != null && string.Equals(cachedDir, dir, StringComparison.OrdinalIgnoreCase))
                    return cachedGb;

                GbDb diskDb = null;
                string diskPath = Path.Combine(dir, "mod_match_db_v1.txt.gz");
                if (File.Exists(diskPath))
                {
                    try { diskDb = ParseGbGzip(File.ReadAllBytes(diskPath)); } catch { diskDb = null; }
                }

                GbDb embDb = null;
                if (DirOverrideForTest == null)
                {
                    var embBytes = ReadEmbeddedResource(EmbeddedGbResource);
                    if (embBytes != null) embDb = ParseGbGzip(embBytes);
                }

                GbDb best = null;
                if (diskDb != null && embDb != null)
                    best = diskDb.GeneratedUtc >= embDb.GeneratedUtc ? diskDb : embDb;
                else
                    best = diskDb ?? embDb ?? new GbDb();

                MergeLocalGbEntries(best);
                cachedGb = best;
                cachedDir = dir;
                return cachedGb;
            }
        }

        static GhDb GetGhDb()
        {
            string dir = StoreDir;
            lock (gate)
            {
                if (cachedGh != null && string.Equals(cachedDir, dir, StringComparison.OrdinalIgnoreCase))
                    return cachedGh;

                GhDb diskDb = null;
                string diskPath = Path.Combine(dir, "github_match_db_v1.txt.gz");
                if (File.Exists(diskPath))
                {
                    try { diskDb = ParseGhGzip(File.ReadAllBytes(diskPath)); } catch { diskDb = null; }
                }

                GhDb embDb = null;
                if (DirOverrideForTest == null)
                {
                    var embBytes = ReadEmbeddedResource(EmbeddedGhResource);
                    if (embBytes != null) embDb = ParseGhGzip(embBytes);
                }

                GhDb best = null;
                if (diskDb != null && embDb != null)
                    best = diskDb.GeneratedUtc >= embDb.GeneratedUtc ? diskDb : embDb;
                else
                    best = diskDb ?? embDb ?? new GhDb();

                cachedGh = best;
                cachedDir = dir;
                return cachedGh;
            }
        }

        static bool IsGenericFile(string relPath)
        {
            string p = (relPath ?? "").Replace('\\', '/').Trim().ToLowerInvariant();
            if (p.Length == 0 || p.EndsWith("/")) return true;
            if (p.Contains("__macosx/")) return true;
            int slash = p.LastIndexOf('/');
            string baseName = slash >= 0 ? p.Substring(slash + 1) : p;
            if (GenericNames.Contains(baseName) || baseName.StartsWith("._", StringComparison.Ordinal)) return true;
            if (baseName.StartsWith("readme", StringComparison.Ordinal) || baseName.StartsWith("license", StringComparison.Ordinal)
                || baseName.StartsWith("credits", StringComparison.Ordinal) || baseName.StartsWith("changelog", StringComparison.Ordinal))
                return true;
            string ext = Path.GetExtension(baseName);
            return !string.IsNullOrEmpty(ext) && GenericExts.Contains(ext);
        }

        // Mirrors tools/crawl_db.py select_distinctive_sigs deterministically so client & DB pick the exact same files.
        public static List<SigEntry> HashLocalDistinctiveFiles(string rootDir, IModTreeV221 tree, CancellationToken ct, out int totalDistinctive)
        {
            totalDistinctive = 0;
            var result = new List<SigEntry>();
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir)) return result;

            List<KeyValuePair<string, long>> all = null;
            try
            {
                if (tree is LocalModTreeV221) all = tree.AllFiles();
                else all = new LocalModTreeV221(rootDir).AllFiles();
            }
            catch { return result; }
            if (all == null || all.Count == 0) return result;

            var candidates = new List<Tuple<int, long, string, long>>(); // tier, sortSize, relPath, size
            foreach (var kv in all)
            {
                if (kv.Value < 128 || IsGenericFile(kv.Key)) continue;
                string ext = Path.GetExtension(kv.Key) ?? "";
                bool pref = PreferredExts.Contains(ext);
                int tier;
                long sortVal;
                if (kv.Value >= 1024 && kv.Value <= 16L * 1024 * 1024)
                {
                    tier = pref ? 0 : 1;
                    sortVal = -kv.Value;
                }
                else if (kv.Value > 16L * 1024 * 1024)
                {
                    tier = 2;
                    sortVal = kv.Value;
                }
                else
                {
                    tier = 3;
                    sortVal = -kv.Value;
                }
                candidates.Add(Tuple.Create(tier, sortVal, kv.Key, kv.Value));
            }

            totalDistinctive = candidates.Count;
            if (candidates.Count == 0) return result;

            candidates.Sort((a, b) =>
            {
                int c = a.Item1.CompareTo(b.Item1);
                if (c != 0) return c;
                c = a.Item2.CompareTo(b.Item2);
                if (c != 0) return c;
                return StringComparer.OrdinalIgnoreCase.Compare(a.Item3, b.Item3);
            });

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in candidates)
            {
                if (result.Count >= MaxLocalFilesToHash) break;
                ct.ThrowIfCancellationRequested();
                // Skip hashing huge >64 MB files during fast lookup if we already have smaller files
                if (item.Item4 > 64L * 1024 * 1024 && result.Count > 0) continue;
                string full = Path.Combine(rootDir, item.Item3.Replace('/', Path.DirectorySeparatorChar));
                uint crc;
                if (!DeepFileMatchV2211.TryCrc32File(full, out crc) || crc == 0) continue;
                var sig = new SigEntry { Crc32 = crc, Size = item.Item4 };
                if (seen.Add(sig.Key)) result.Add(sig);
            }
            return result;
        }

        // First-priority lookup for BOTH Quick Scan and Deep Scan (Switch SD/USB & Emulator Mode).
        public static RankedCandidateV2200 TryMatchGameBanana(ScanHintsV2200 h, bool deep, CancellationToken ct)
        {
            if (!Enabled || h == null) return null;
            EnsureBackgroundRefresh();

            var db = GetGbDb();
            if (db == null || db.SigIndex.Count == 0) return null;

            string dir = h.Dir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            int totalDistinctive;
            var localSigs = HashLocalDistinctiveFiles(dir, h.TreeV226, ct, out totalDistinctive);
            if (localSigs.Count == 0) return null;

            var modHits = new Dictionary<string, int>(StringComparer.Ordinal);
            var uploadHits = new Dictionary<int, int>();
            int matchedSigs = 0;

            foreach (var sig in localSigs)
            {
                List<int> uidxs;
                if (!db.SigIndex.TryGetValue(sig.Key, out uidxs) || uidxs == null || uidxs.Count == 0) continue;
                matchedSigs++;
                var seenModsForSig = new HashSet<string>(StringComparer.Ordinal);
                foreach (var ui in uidxs)
                {
                    if (ui < 0 || ui >= db.Uploads.Count || db.Uploads[ui] == null) continue;
                    var u = db.Uploads[ui];
                    int curU; uploadHits.TryGetValue(ui, out curU); uploadHits[ui] = curU + 1;
                    if (seenModsForSig.Add(u.ModId))
                    {
                        int curM; modHits.TryGetValue(u.ModId, out curM); modHits[u.ModId] = curM + 1;
                    }
                }
            }

            if (modHits.Count == 0) return null;

            // Require sufficient distinctive evidence:
            // - Multi-file mods (>=2 distinctive files): at least 2 matching distinctive files.
            // - 1-file mods: 1 matching distinctive file with size >= 1024 bytes.
            int minRequired = localSigs.Count >= 6 ? Math.Max(3, (localSigs.Count + 1) / 2) : (localSigs.Count >= 2 ? 2 : 1);
            if (localSigs.Count == 1 && localSigs[0].Size < 1024) return null;

            var strongMods = modHits.Where(kv => kv.Value >= minRequired).OrderByDescending(kv => kv.Value).ToList();
            if (strongMods.Count == 0) return null;

            // Ambiguity safety rule: if multiple distinct GameBanana pages match (e.g. a skin also inside a pack),
            // NEVER guess — fall back to the normal scan!
            if (strongMods.Count > 1) return null;

            string winModId = strongMods[0].Key;
            int winCount = strongMods[0].Value;
            GbModInfo info;
            db.Mods.TryGetValue(winModId, out info);
            string title = info != null && !string.IsNullOrEmpty(info.Title) ? info.Title : ("GameBanana #" + winModId);
            string author = info != null ? (info.Author ?? "") : "";

            // Pick the winning upload on this mod ID if unambiguous
            var modUploads = uploadHits
                .Where(kv => db.Uploads[kv.Key] != null && db.Uploads[kv.Key].ModId == winModId)
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => Math.Abs(db.Uploads[kv.Key].SigCount - localSigs.Count))
                .ToList();

            GbUploadInfo bestUpload = null;
            if (modUploads.Count == 1)
                bestUpload = db.Uploads[modUploads[0].Key];
            else if (modUploads.Count > 1 && modUploads[0].Value > modUploads[1].Value)
                bestUpload = db.Uploads[modUploads[0].Key];

            // v2.2.27: guard against reused-base-mod subset collisions (e.g. a 15-file mod reusing files from a 68-file mod)
            // and fighter mismatches; when uncertain, fall back to normal Deep Scan instead of short-circuiting.
            if (bestUpload != null && bestUpload.SigCount >= 3 && totalDistinctive > bestUpload.SigCount * 2)
                return null;
            if (IsDbFighterMismatchV2227(h, title))
                return null;
            if (winCount < localSigs.Count && bestUpload != null && totalDistinctive > bestUpload.SigCount
                && !HasDistinctiveWordOverlapV2227(h, title))
                return null;

            string hint = "matched in mod database (" + winCount + "/" + localSigs.Count + " CRC32 verified) ✓";
            var hints = new List<string> { hint };

            if (bestUpload != null && !string.IsNullOrEmpty(bestUpload.FileId) && !string.IsNullOrEmpty(h.Folder))
            {
                UploadMatchV2218.RecordDatabaseUploadV2225(h.Folder, winModId, bestUpload.FileId, bestUpload.FileName, bestUpload.Desc);
                if (!string.IsNullOrEmpty(bestUpload.FileName))
                    hints.Add("upload: " + title + " (" + bestUpload.FileName + ")");
            }

            var gb = new GbSearchCandidate
            {
                ModId = winModId,
                Name = title,
                Author = author,
                ProfileUrl = "https://gamebanana.com/mods/" + winModId,
                Score = 1.0,
                Confidence = "high",
                HintsV2200 = string.Join(" · ", hints.ToArray())
            };

            return new RankedCandidateV2200
            {
                Gb = gb,
                Confidence = 100,
                Order = 300,
                Hints = hints
            };
        }

        // v2.2.27: reject DB hit if local fighter is known and DB title explicitly names a different fighter without naming ours.
        internal static bool IsDbFighterMismatchV2227(ScanHintsV2200 h, string dbTitle)
        {
            if (h == null || string.IsNullOrEmpty(h.Fighter) || string.IsNullOrEmpty(dbTitle)) return false;
            string tl = " " + Regex.Replace(dbTitle.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim() + " ";
            string lf = Regex.Replace(h.Fighter.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
            if (lf.Length == 0 || tl.Contains(" " + lf + " ")) return false;
            foreach (var kv in FighterSlotsV1514.FighterNames)
            {
                string fn = Regex.Replace((kv.Value ?? "").ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
                if (fn.Length < 4 || fn == lf || fn.Contains(lf) || lf.Contains(fn)) continue;
                if (tl.Contains(" " + fn + " ")) return true;
            }
            return false;
        }

        // v2.2.27: true when folder/display shares at least one >=4-char non-fighter, non-generic word with dbTitle.
        internal static bool HasDistinctiveWordOverlapV2227(ScanHintsV2200 h, string dbTitle)
        {
            if (h == null || string.IsNullOrEmpty(dbTitle)) return false;
            string fLow = (h.Fighter ?? "").ToLowerInvariant();
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "skin", "mods", "pack", "over", "smash", "ultimate", "wifi", "safe", "slot", "fighter", "stage", "color", "recolor", "voice", "music" };
            var folderWords = Regex.Split(((h.Folder ?? "") + " " + (h.Display ?? "")).ToLowerInvariant(), @"[^a-z0-9]+")
                .Where(w => w.Length >= 4 && !skip.Contains(w) && (fLow.Length == 0 || !fLow.Contains(w))).Distinct().ToList();
            if (folderWords.Count == 0) return true;
            string tl = dbTitle.ToLowerInvariant();
            foreach (var w in folderWords) if (tl.Contains(w)) return true;
            return false;
        }

        // Local learning + opt-in anonymous community hint sharing after a CRC32-proven Deep Scan match.
        public static void LearnFromDeepScan(ScanHintsV2200 h, RankedCandidateV2200 top)
        {
            if (!Enabled || h == null || top == null || top.Gb == null) return;
            if (string.IsNullOrEmpty(top.Gb.ModId) || top.Confidence < 95) return;
            string ht = top.HintText ?? "";
            bool crcProven = ht.IndexOf("CRC32 verified", StringComparison.OrdinalIgnoreCase) >= 0
                || ht.IndexOf("checksums ✓", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!crcProven) return;
            // Don't re-record if this already came from the DB itself
            if (ht.IndexOf("matched in mod database", StringComparison.OrdinalIgnoreCase) >= 0) return;

            string dir = h.Dir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

            try
            {
                int totalDist;
                var sigs = HashLocalDistinctiveFiles(dir, h.TreeV226, CancellationToken.None, out totalDist);
                if (sigs.Count == 0) return;
                if (sigs.Count == 1 && sigs[0].Size < 1024) return;

                string fileId = "", fileName = "";
                if (!string.IsNullOrEmpty(h.Folder))
                {
                    var ur = UploadMatchV2218.CachedResult(h.Folder, top.Gb.ModId);
                    if (ur != null && ur.Link != null && ur.Link.Resolved)
                    {
                        fileId = ur.Link.FileId ?? "";
                        fileName = ur.Link.FileName ?? "";
                    }
                }

                SaveLocalEntry(top.Gb.ModId, top.Gb.Name ?? "", top.Gb.Author ?? "", fileId, fileName, sigs);

                if (ShareOptIn && (SharingAvailableV2226 || SubmitHookForTest != null))
                    EnqueueAnonymousShare(top.Gb.ModId, fileId, sigs);
            }
            catch { }
        }

        static string San(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        static void SaveLocalEntry(string modId, string title, string author, string fileId, string fileName, List<SigEntry> sigs)
        {
            string path = Path.Combine(StoreDir, "mod_match_db_local_v2.txt");
            string sigStr = string.Join(",", sigs.Select(s => s.Key).ToArray());
            string line = "L\t" + San(modId) + "\t" + San(title) + "\t" + San(author) + "\t" + San(fileId) + "\t" + San(fileName) + "\t" + sigStr;
            lock (gate)
            {
                try
                {
                    var existing = File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8).ToList() : new List<string>();
                    if (!existing.Contains(line))
                    {
                        existing.Add(line);
                        if (existing.Count > 5000) existing = existing.Skip(existing.Count - 5000).ToList();
                        File.WriteAllLines(path, existing.ToArray(), Encoding.UTF8);
                        cachedGb = null;
                    }
                }
                catch { }
            }
        }

        public static string BuildSharePayloadJson(string modId, string fileId, List<SigEntry> sigs)
        {
            // Strictly ONLY GameBanana modId, fileId, and file crc32/size — ZERO folder names, paths, user IDs, or tokens!
            var sb = new StringBuilder();
            sb.Append("{\"modId\":\"").Append(San(modId)).Append("\"");
            if (!string.IsNullOrEmpty(fileId))
                sb.Append(",\"fileId\":\"").Append(San(fileId)).Append("\"");
            sb.Append(",\"sigs\":[");
            for (int i = 0; i < sigs.Count && i < 16; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"crc32\":\"").Append(sigs[i].Crc32.ToString("x8", CultureInfo.InvariantCulture))
                  .Append("\",\"size\":").Append(sigs[i].Size.ToString(CultureInfo.InvariantCulture)).Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        static void EnqueueAnonymousShare(string modId, string fileId, List<SigEntry> sigs)
        {
            try
            {
                string payload = BuildSharePayloadJson(modId, fileId, sigs);
                string qPath = Path.Combine(StoreDir, "pending_shares.jsonl");
                lock (gate)
                {
                    var lines = File.Exists(qPath) ? File.ReadAllLines(qPath, Encoding.UTF8).Where(l => !string.IsNullOrWhiteSpace(l)).ToList() : new List<string>();
                    if (!lines.Contains(payload))
                    {
                        lines.Add(payload);
                        if (lines.Count > MaxPendingShares) lines = lines.Skip(lines.Count - MaxPendingShares).ToList();
                        File.WriteAllLines(qPath, lines.ToArray(), Encoding.UTF8);
                    }
                }
                if (SubmitHookForTest != null)
                {
                    FlushPendingSharesSync();
                }
                else
                {
                    FlushPendingSharesAsync();
                }
            }
            catch { }
        }

        static void FlushPendingSharesAsync()
        {
            if (Program.SelfTestRunV1422 && SubmitHookForTest == null) return;
            ThreadPool.QueueUserWorkItem(_ => FlushPendingSharesSync());
        }

        static void FlushPendingSharesSync()
        {
            string qPath = Path.Combine(StoreDir, "pending_shares.jsonl");
            List<string> pending;
            lock (gate)
            {
                if (!File.Exists(qPath)) return;
                pending = File.ReadAllLines(qPath, Encoding.UTF8).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            }
            if (pending.Count == 0) return;

            var remaining = new List<string>();
            for (int i = 0; i < pending.Count; i++)
            {
                string json = pending[i];
                bool sent = false;
                string submitUrlV2226 = SubmitUrlV2226;
                if (SubmitHookForTest == null && string.IsNullOrEmpty(submitUrlV2226)) break;   // v2.2.26: no endpoint configured; keep queued
                try
                {
                    if (SubmitHookForTest != null)
                    {
                        SubmitHookForTest(submitUrlV2226, json);
                        sent = true;
                    }
                    else
                    {
                        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                        var req = (HttpWebRequest)WebRequest.Create(submitUrlV2226);
                        req.Method = "POST";
                        req.ContentType = "application/json; charset=utf-8";
                        req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                        req.Timeout = 8000;
                        req.ReadWriteTimeout = 8000;
                        byte[] body = Encoding.UTF8.GetBytes(json);
                        req.ContentLength = body.Length;
                        using (var rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
                        using (var resp = (HttpWebResponse)req.GetResponse())
                        {
                            int code = (int)resp.StatusCode;
                            if (code >= 200 && code < 300) sent = true;
                            else if (code == 400 || code == 413) sent = true; // drop invalid payload
                        }
                    }
                }
                catch { sent = false; }

                if (!sent)
                {
                    // Keep this and all remaining items for silent retry later
                    for (int j = i; j < pending.Count; j++) remaining.Add(pending[j]);
                    break;
                }
            }

            lock (gate)
            {
                try
                {
                    if (remaining.Count == 0)
                    {
                        if (File.Exists(qPath)) File.Delete(qPath);
                    }
                    else
                    {
                        File.WriteAllLines(qPath, remaining.ToArray(), Encoding.UTF8);
                    }
                }
                catch { }
            }
        }

        // ---------------- GitHub Switch CFW Component Lookup ----------------

        public sealed class GhDbHit
        {
            public string Repo = "";
            public string Tag = "";
            public string Asset = "";
            public bool Sha256Verified;
        }

        public static GhDbHit TryMatchGitHub(ComponentRow row)
        {
            if (!Enabled || row == null) return null;
            EnsureBackgroundRefresh();

            var db = GetGhDb();
            if (db == null || db.Releases.Count == 0) return null;

            string localPath = ResolveLocalComponentFile(row);
            if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath)) return null;

            try
            {
                var fi = new FileInfo(localPath);
                if (fi.Length < 256 || fi.Length > 32L * 1024 * 1024) return null;

                string sha = ComputeSha256Hex(localPath);
                List<int> idxs;
                if (!string.IsNullOrEmpty(sha) && db.ShaIndex.TryGetValue(sha, out idxs) && idxs != null && idxs.Count > 0)
                {
                    var repos = idxs.Select(i => db.Releases[i].Repo).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    if (repos.Count == 1)
                    {
                        var r = db.Releases[idxs[0]];
                        return new GhDbHit { Repo = r.Repo, Tag = r.Tag, Asset = r.Asset, Sha256Verified = true };
                    }
                    return null;
                }

                uint crc;
                if (DeepFileMatchV2211.TryCrc32File(localPath, out crc) && crc != 0)
                {
                    string fname = Path.GetFileName(localPath).ToLowerInvariant();
                    string key = crc.ToString("x8", CultureInfo.InvariantCulture) + ":" + fi.Length.ToString(CultureInfo.InvariantCulture) + ":" + fname;
                    if (db.CrcIndex.TryGetValue(key, out idxs) && idxs != null && idxs.Count > 0)
                    {
                        var repos = idxs.Select(i => db.Releases[i].Repo).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        if (repos.Count == 1)
                        {
                            var r = db.Releases[idxs[0]];
                            return new GhDbHit { Repo = r.Repo, Tag = r.Tag, Asset = r.Asset, Sha256Verified = false };
                        }
                    }
                }
            }
            catch { }
            return null;
        }


        // v2.2.29: a multi-copy row stores "a, b, c (3 copies)"; hash the first real file.
        static string FirstCopyPathV2229(string switchPath)
        {
            foreach (var part in (switchPath ?? "").Split(','))
            {
                string p = part.Trim();
                int par = p.IndexOf(" (", StringComparison.Ordinal);
                if (par > 0) p = p.Substring(0, par).Trim();
                if (p.Length > 0) return p;
            }
            return "";
        }

        static string ResolveLocalComponentFile(ComponentRow row)
        {
            try
            {
                string sp = FirstCopyPathV2229(row.SwitchPath).Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                if (string.IsNullOrEmpty(sp)) return null;
                if (Path.IsPathRooted(sp) && File.Exists(sp)) return sp;
                string root = SourceRankerV2200.RootOverride;
                if (!string.IsNullOrEmpty(root))
                {
                    string p = Path.Combine(root, sp);
                    if (File.Exists(p)) return p;
                }
                string sd = EmulatorModeV200.On && EmulatorModeV200.Active != null ? EmulatorModeV200.Active.SdRoot : MainWindow.ToolRootOverrideForTestV1514;
                if (!string.IsNullOrEmpty(sd))
                {
                    string p = Path.Combine(sd, sp);
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        static string ComputeSha256Hex(string path)
        {
            try
            {
                using (var sha = SHA256.Create())
                using (var fs = File.OpenRead(path))
                {
                    byte[] h = sha.ComputeHash(fs);
                    var sb = new StringBuilder(64);
                    for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        // One-time non-intrusive opt-in prompt (never shown in self-tests)
        public static void MaybePromptOptInOnce(Window owner)
        {
            if (Program.SelfTestRunV1422 || SharePromptShown || ShareOptIn) return;
            if (!SharingAvailableV2226) return;   // v2.2.26: no prompt while no collector endpoint is configured
            SharePromptShown = true;
            try
            {
                string msg = "Help grow the shared SwitchModsMatchDB?\n\n"
                    + "When enabled, verified Deep Scan matches send ONLY the GameBanana mod ID, upload ID, and file CRC32/sizes.\n"
                    + "Never sends folder names, paths, user IDs, or personal info. You can change this anytime in Settings.\n\n"
                    + "Enable anonymous verified-match sharing?";
                var res = owner != null
                    ? MessageBox.Show(owner, msg, "Shared Mod Database (Optional)", MessageBoxButton.YesNo, MessageBoxImage.Question)
                    : MessageBox.Show(msg, "Shared Mod Database (Optional)", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (res == MessageBoxResult.Yes) ShareOptIn = true;
            }
            catch { }
        }
    }

    public partial class SettingsWindow
    {
        CheckBox modDbShareChkV2225;

        void AddModDbSettingV2225(StackPanel sp)
        {
            if (!ModMatchDbV2225.SharingAvailableV2226) return;   // v2.2.26: hidden when no collector endpoint is configured
            modDbShareChkV2225 = new CheckBox
            {
                Content = "Share verified mod checksums to help grow the community database (opt-in)",
                IsChecked = ModMatchDbV2225.ShareOptIn,
                Foreground = Fg,
                Margin = new Thickness(0, 8, 0, 2),
                Tag = "SettingsModDbShareV2225"
            };
            sp.Children.Add(modDbShareChkV2225);
            sp.Children.Add(new TextBlock
            {
                Text = "Off by default. When enabled, sends only the GameBanana mod ID, upload ID, and file CRC32/sizes for CRC-verified matches. Never sends folder names, paths, or personal info.",
                Foreground = Muted,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20, 0, 0, 4)
            });
        }

        void SaveModDbSettingV2225()
        {
            if (modDbShareChkV2225 != null)
                ModMatchDbV2225.ShareOptIn = modDbShareChkV2225.IsChecked == true;
        }
    }
}
