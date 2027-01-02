// v1.4.23: Opt-in background Deep Scan engine for both Smash /ultimate/mods/ (GameBanana)
// and Switch Mods / Smash Plugins (GitHub).
// Read-only Switch access only (never writes or deletes anything on the Switch).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchAutoUpdater
{
    public class DeepScanGbCandidate
    {
        public GbSearchCandidate Candidate = new GbSearchCandidate();
        public string Section = "Mod";   // Mod | Wip | Sound
        public double DeepScore = 0;     // 0..100
        public List<string> MatchReasons = new List<string>();
    }

    public class DeepScanGbResult
    {
        public List<DeepScanGbCandidate> Candidates = new List<DeepScanGbCandidate>();
        public List<string> Signals = new List<string>();
        public List<string> Queries = new List<string>();
        public string DetectedTitle = "";
        public string DetectedAuthors = "";
        public string DetectedFighter = "";
        public string DetectedSlot = "";
        public string DetectedStage = "";
        public bool HasSoundBank = false;
        public bool HasUiReplace = false;
        public string DirectGbId = "";
        public string Summary = "";
        public bool Cancelled = false;
        public string Error = "";
        public WifiLimitInfoV2212 WifiLimitV2212;
        public string WifiConnectionV2212 = "", WifiNoticeV2212 = "";
        public ISwitchFs WifiFsV2212;
    }

    public class DeepScanGhCandidate
    {
        public GhRepoCandidate Repo = new GhRepoCandidate();
        public int Confidence = 0;
        public string MatchedAsset = "";
        public List<string> MatchReasons = new List<string>();
    }

    public class DeepScanGhResult
    {
        public List<DeepScanGhCandidate> Candidates = new List<DeepScanGhCandidate>();
        public List<string> Signals = new List<string>();
        public List<string> ExtractedUrls = new List<string>();
        public List<string> ExtractedSymbols = new List<string>();
        public List<string> Queries = new List<string>();
        public string TargetFileName = "";
        public string Summary = "";
        public bool Cancelled = false;
        public string Error = "";
    }

    public static class DeepScanEngineV1423
    {
        // Deterministic test hooks (null = real Switch / network calls).
        public static Func<ISwitchFs> FsHookForTest = null;
        public static Func<string, string, List<GbSearchCandidate>> GbSectionSearchHookForTest = null;
        public static Func<string, GhSearchResult> GhSearchHookForTest = null;
        public static Func<string, List<string>> GhReleaseAssetsHookForTest = null;

        // ---------------- Smash /ultimate/mods/ (GameBanana) Deep Scan ----------------

        static string ReadUtf8(ISwitchFs fs, string relPath, int maxBytes)
        {
            if (fs == null || string.IsNullOrEmpty(relPath)) return "";
            try
            {
                var b = fs.ReadBytes(relPath, maxBytes);
                if (b == null || b.Length == 0) return "";
                return Encoding.UTF8.GetString(b);
            }
            catch { return ""; }
        }

        static List<FsEntry> SafeList(ISwitchFs fs, string relPath)
        {
            if (fs == null) return new List<FsEntry>();
            try { return fs.List(relPath) ?? new List<FsEntry>(); }
            catch { return new List<FsEntry>(); }
        }

        static string CleanModTitle(string raw)
        {
            string s = (raw ?? "").Trim();
            s = Regex.Replace(s, @"^\[[^\]]+\]\s*", "");
            s = Regex.Replace(s, @"\s*\((?:c\d{2}|slot\s*\d+|v?\d+(?:\.\d+)*|custom|local)[^)]*\)\s*$", "", RegexOptions.IgnoreCase);
            s = s.Replace('_', ' ').Replace('-', ' ');
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s;
        }

        static string ExtractJsonString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        public static List<GbSearchCandidate> QueryGameBananaSection(string query, string modelName)
        {
            if (GbSectionSearchHookForTest != null)
                return ModsOnlyV2124(GbSectionSearchHookForTest(query, modelName) ?? new List<GbSearchCandidate>());

            var res = new List<GbSearchCandidate>();
            if (string.IsNullOrWhiteSpace(query)) return res;
            try
            {
                // GameBanana API v11 Util/Search/Results scoped to SSBU (game ID 6498) and ModelName (Mod / Wip / Sound).
                string url = "https://gamebanana.com/apiv11/Util/Search/Results?_nPage=1&_nPerpage=8&_idGameRow=6498&_sModelName=" +
                    Uri.EscapeDataString(modelName ?? "Mod") + "&_sSearchString=" + Uri.EscapeDataString(query);
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.UserAgent = "SwitchAutoUpdater/" + RemoteSources.AppVersion;
                string body = "";
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    body = sr.ReadToEnd();

                if (string.IsNullOrEmpty(body)) return res;
                // v2.1.24 (Eric): parse top-level records only. The old flat regex also matched the nested
                // _aSubmitter object, so Deep Scan listed mod AUTHORS (member profiles) instead of mods.
                foreach (var cand in GameBananaDiscovery.ParseSearchRecords(body))
                {
                    if (cand == null || string.IsNullOrEmpty(cand.ModId)) continue;
                    string purl = cand.ProfileUrl ?? "";
                    if (purl.IndexOf("/members/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (purl.IndexOf("/mods/", StringComparison.OrdinalIgnoreCase) < 0) continue;   // Mod results only
                    res.Add(cand);
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return ModsOnlyV2124(res);
        }

        // v2.1.24: Deep Scan lists GameBanana Mod submissions only (never member / author profiles, Wips or Sounds).
        public static List<GbSearchCandidate> ModsOnlyV2124(List<GbSearchCandidate> list)
        {
            var outp = new List<GbSearchCandidate>();
            foreach (var c in list ?? new List<GbSearchCandidate>())
            {
                if (c == null || string.IsNullOrEmpty(c.ModId)) continue;
                string u = (c.ProfileUrl ?? "").ToLowerInvariant();
                if (u.IndexOf("/members/", StringComparison.Ordinal) >= 0 || u.IndexOf("/wips/", StringComparison.Ordinal) >= 0 || u.IndexOf("/sounds/", StringComparison.Ordinal) >= 0) continue;
                if (u.Length > 0 && u.IndexOf("/mods/", StringComparison.Ordinal) < 0) continue;
                outp.Add(c);
            }
            return outp;
        }

        public static DeepScanGbResult ScanGameBananaMod(ComponentRow row, ISwitchFs fs, CancellationToken ct, Action<int, int, string> onProgress)
        {
            var res = new DeepScanGbResult();
            if (row == null) { res.Error = "No mod selected."; return res; }
            string folder = GbLinkHelper.FolderOf(row);
            string baseRel = (row.SwitchPath ?? "").Replace('\\', '/').Trim('/');
            if (baseRel.Length == 0 && folder.Length > 0) baseRel = "ultimate/mods/" + folder;

            if (onProgress != null) onProgress(1, 6, "Inspecting mod files in /" + baseRel + "…");
            if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }

            if (fs == null && FsHookForTest != null) fs = FsHookForTest();

            // 1. Inspect info.toml, config.json, README, and shallow directory tree (fighter/, stage/, sound/bank/bgm/, ui/replace/)
            if (fs != null && baseRel.Length > 0)
            {
                string toml = ReadUtf8(fs, baseRel + "/info.toml", 32768);
                if (toml.Length > 0)
                {
                    var info = GameBananaClient.ParseInfoToml(toml);
                    if (!string.IsNullOrEmpty(info.DisplayName)) { res.DetectedTitle = info.DisplayName; res.Signals.Add("info.toml title: " + info.DisplayName); }
                    string auth = !string.IsNullOrEmpty(info.Authors) ? info.Authors : GameBananaDiscovery.ParseTomlAuthors(toml);
                    if (!string.IsNullOrEmpty(auth)) { res.DetectedAuthors = auth; res.Signals.Add("info.toml author: " + auth); }
                    if (!string.IsNullOrEmpty(info.GameBananaId)) { res.DirectGbId = info.GameBananaId; res.Signals.Add("info.toml GameBanana #" + info.GameBananaId); }
                    if (!string.IsNullOrEmpty(info.Category)) res.Signals.Add("info.toml category: " + info.Category);
                }

                string cfgJson = ReadUtf8(fs, baseRel + "/config.json", 32768);
                if (cfgJson.Length > 0)
                {
                    res.Signals.Add("config.json present");
                    var fm = Regex.Match(cfgJson, @"fighter/([a-z0-9_]+)/[^""]*?(c\d{2})", RegexOptions.IgnoreCase);
                    if (fm.Success)
                    {
                        res.DetectedFighter = fm.Groups[1].Value.ToLowerInvariant();
                        res.DetectedSlot = fm.Groups[2].Value.ToLowerInvariant();
                        res.Signals.Add("config.json fighter/" + res.DetectedFighter + "/" + res.DetectedSlot);
                    }
                }

                // Check readme files for author or GameBanana URL
                var topEntries = SafeList(fs, baseRel);
                foreach (var e in topEntries)
                {
                    if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                    if (e == null) continue;
                    string low = (e.Name ?? "").ToLowerInvariant();
                    if (!e.IsDir && (low.StartsWith("readme") || low.EndsWith(".txt") || low.EndsWith(".md")))
                    {
                        string txt = ReadUtf8(fs, baseRel + "/" + e.Name, 16384);
                        var gbUrl = Regex.Match(txt, @"gamebanana\.com/(?:mods|wips|sounds)/(\d+)", RegexOptions.IgnoreCase);
                        if (gbUrl.Success && res.DirectGbId.Length == 0)
                        {
                            res.DirectGbId = gbUrl.Groups[1].Value;
                            res.Signals.Add(e.Name + ": GameBanana #" + res.DirectGbId);
                        }
                        if (res.DetectedAuthors.Length == 0)
                        {
                            var am = Regex.Match(txt, @"(?im)^s*(?:author|by|creator)s*[:-]s*([^
]{2,40})");
                            if (am.Success) { res.DetectedAuthors = am.Groups[1].Value.Trim(); res.Signals.Add(e.Name + " author: " + res.DetectedAuthors); }
                        }
                    }
                    else if (e.IsDir && low == "fighter")
                    {
                        var fighters = SafeList(fs, baseRel + "/fighter").Where(x => x != null && x.IsDir).ToList();
                        if (fighters.Count > 0)
                        {
                            res.DetectedFighter = fighters[0].Name.ToLowerInvariant();
                            // Look for cXX slot inside model/body or directly under fighter/<name>
                            string slot = "";
                            foreach (var sub in new[] { "model/body", "model", "" })
                            {
                                string p = sub.Length > 0 ? (baseRel + "/fighter/" + fighters[0].Name + "/" + sub) : (baseRel + "/fighter/" + fighters[0].Name);
                                var slots = SafeList(fs, p).Where(x => x != null && x.IsDir && Regex.IsMatch(x.Name, @"^c\d{2}$", RegexOptions.IgnoreCase)).ToList();
                                if (slots.Count > 0) { slot = slots[0].Name.ToLowerInvariant(); break; }
                            }
                            if (slot.Length > 0) res.DetectedSlot = slot;
                            res.Signals.Add("fighter/" + res.DetectedFighter + (slot.Length > 0 ? "/" + slot : ""));
                        }
                    }
                    else if (e.IsDir && low == "stage")
                    {
                        var stages = SafeList(fs, baseRel + "/stage").Where(x => x != null && x.IsDir).ToList();
                        if (stages.Count > 0)
                        {
                            res.DetectedStage = stages[0].Name.ToLowerInvariant();
                            res.Signals.Add("stage/" + res.DetectedStage);
                        }
                    }
                    else if (e.IsDir && low == "sound")
                    {
                        var sSubs = SafeList(fs, baseRel + "/sound/bank/bgm");
                        if (sSubs.Count > 0 || SafeList(fs, baseRel + "/sound/bank").Count > 0)
                        {
                            res.HasSoundBank = true;
                            res.Signals.Add("sound/bank/bgm audio mod");
                        }
                    }
                    else if (e.IsDir && low == "ui")
                    {
                        if (SafeList(fs, baseRel + "/ui/replace").Count > 0 || SafeList(fs, baseRel + "/ui/replace_patch").Count > 0)
                        {
                            res.HasUiReplace = true;
                            res.Signals.Add("ui/replace assets");
                        }
                    }
                }
            }

            if (res.DetectedTitle.Length == 0) res.DetectedTitle = CleanModTitle(row.Component);
            if (res.DetectedAuthors.Length == 0 && !string.IsNullOrEmpty(row.ModAuthors)) res.DetectedAuthors = row.ModAuthors;

            if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
            if (onProgress != null) onProgress(2, 6, "Building expanded GameBanana queries…");

            // 2. Build expanded queries
            var queries = new List<string>();
            Action<string> addQ = q =>
            {
                string c = (q ?? "").Trim();
                if (c.Length < 2) return;
                if (!queries.Any(x => x.Equals(c, StringComparison.OrdinalIgnoreCase))) queries.Add(c);
            };
            addQ(res.DetectedTitle);
            addQ(CleanModTitle(folder));
            if (res.DetectedFighter.Length > 0 && res.DetectedTitle.IndexOf(res.DetectedFighter, StringComparison.OrdinalIgnoreCase) < 0)
                addQ(res.DetectedFighter + " " + res.DetectedTitle);
            if (res.DetectedStage.Length > 0 && res.DetectedTitle.IndexOf(res.DetectedStage, StringComparison.OrdinalIgnoreCase) < 0)
                addQ(res.DetectedStage + " " + res.DetectedTitle);
            if (res.DetectedAuthors.Length > 0)
                addQ(res.DetectedTitle + " " + res.DetectedAuthors.Split(',')[0].Trim());
            res.Queries.AddRange(queries);

            // 3. Query across Mod, Wip, Sound
            var sections = new[] { "Mod" };   // v2.1.24 (Eric): Deep Scan returns SSBU Mod results only
            var byId = new Dictionary<string, DeepScanGbCandidate>(StringComparer.OrdinalIgnoreCase);

            int step = 2;
            int totalSteps = 2 + sections.Length + 1;
            foreach (var sec in sections)
            {
                if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                step++;
                if (onProgress != null) onProgress(step, totalSteps, "Searching GameBanana " + sec + "s…");
                foreach (var q in queries.Take(3))
                {
                    if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                    var found = QueryGameBananaSection(q, sec);
                    foreach (var cand in found)
                    {
                        if (cand == null || string.IsNullOrEmpty(cand.ModId)) continue;
                        DeepScanGbCandidate existing;
                        if (!byId.TryGetValue(cand.ModId, out existing))
                        {
                            existing = new DeepScanGbCandidate { Candidate = cand, Section = sec };
                            byId[cand.ModId] = existing;
                        }
                    }
                }
            }

            if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
            if (onProgress != null) onProgress(totalSteps, totalSteps, "Ranking deep scan candidates…");

            // v2.1.24 (Eric): Deep Scan also carries the Quick Match mod results (deduped), so it is never empty
            // or author-only when Quick Match found mods.
            try
            {
                if (!string.IsNullOrWhiteSpace(res.DetectedTitle) && (GbSectionSearchHookForTest != null || !Program.SelfTestRunV1422 || GameBananaDiscovery.SearchHookForTestV2124 != null))
                {
                    foreach (var qc in GameBananaDiscovery.SearchRawForDeepScanV2124(res.DetectedTitle))
                    {
                        if (qc == null || string.IsNullOrEmpty(qc.ModId) || byId.ContainsKey(qc.ModId)) continue;
                        string qu = (qc.ProfileUrl ?? "").ToLowerInvariant();
                        if (qu.IndexOf("/mods/", StringComparison.Ordinal) < 0) continue;
                        byId[qc.ModId] = new DeepScanGbCandidate { Candidate = qc, Section = "Mod" };
                    }
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }

            // 4. Score & attach match-reason badges
            string titleLow = (res.DetectedTitle ?? "").ToLowerInvariant();
            string authLow = (res.DetectedAuthors ?? "").ToLowerInvariant();
            string[] titleWords = titleLow.Split(new[] { ' ', '_', '-', '.', '/' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).Distinct().ToArray();

            foreach (var dc in byId.Values)
            {
                double score = 0;
                var reasons = new List<string>();
                string cname = (dc.Candidate.Name ?? "").ToLowerInvariant();
                string cauth = (dc.Candidate.Author ?? "").ToLowerInvariant();

                if (res.DirectGbId.Length > 0 && dc.Candidate.ModId == res.DirectGbId)
                {
                    score += 65;
                    reasons.Add("Exact ID in mod files");
                }
                if (titleLow.Length > 0 && cname == titleLow)
                {
                    score += 45;
                    reasons.Add("Exact title match");
                }
                else if (titleLow.Length > 0 && (cname.Contains(titleLow) || titleLow.Contains(cname)))
                {
                    score += 32;
                    reasons.Add("Title match");
                }
                else if (titleWords.Length > 0)
                {
                    int hits = titleWords.Count(w => cname.Contains(w));
                    if (hits > 0)
                    {
                        score += Math.Min(30, (hits * 30.0) / titleWords.Length);
                        reasons.Add("Keywords (" + hits + "/" + titleWords.Length + ")");
                    }
                }
                if (authLow.Length > 0 && cauth.Length > 0 && (authLow.Contains(cauth) || cauth.Contains(authLow.Split(',')[0].Trim())))
                {
                    score += 22;
                    dc.Candidate.AuthorMatch = true;
                    reasons.Add("Author: " + dc.Candidate.Author);
                }
                if (res.DetectedFighter.Length > 0 && cname.Contains(res.DetectedFighter))
                {
                    score += 14;
                    reasons.Add("Fighter: " + res.DetectedFighter + (res.DetectedSlot.Length > 0 ? " (" + res.DetectedSlot + ")" : ""));
                }
                if (res.DetectedStage.Length > 0 && cname.Contains(res.DetectedStage))
                {
                    score += 14;
                    reasons.Add("Stage: " + res.DetectedStage);
                }
                if (res.HasSoundBank && dc.Section == "Sound")
                {
                    score += 12;
                    reasons.Add("Section: Sound");
                }
                else if (dc.Section != "Mod")
                {
                    reasons.Add("Section: " + dc.Section);
                }
                if (res.HasUiReplace && (cname.Contains("ui") || cname.Contains("hud") || cname.Contains("css") || cname.Contains("portrait")))
                {
                    score += 8;
                    reasons.Add("UI assets match");
                }

                dc.DeepScore = Math.Min(100, Math.Round(score));
                dc.Candidate.Score = dc.DeepScore / 100.0;
                dc.Candidate.Confidence = dc.DeepScore >= 75 ? "high" : dc.DeepScore >= 45 ? "medium" : "low";
                if (reasons.Count == 0) reasons.Add("Query match");
                dc.MatchReasons = reasons;
            }

            res.Candidates = byId.Values.Where(x => ((x.Candidate.ProfileUrl ?? "").Length == 0 || (x.Candidate.ProfileUrl ?? "").IndexOf("/mods/", StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderByDescending(x => x.DeepScore).ThenBy(x => x.Candidate.Name).Take(12).ToList();
            res.Summary = res.Signals.Count > 0
                ? ("Inspected " + res.Signals.Count + " signal" + (res.Signals.Count == 1 ? "" : "s") + " (" + string.Join(", ", res.Signals.Take(3).ToArray()) + ") · " + res.Candidates.Count + " deep candidate" + (res.Candidates.Count == 1 ? "" : "s"))
                : ("Searched GameBanana Mods · " + res.Candidates.Count + " deep candidate" + (res.Candidates.Count == 1 ? "" : "s"));
            return res;
        }

        // ---------------- Switch Mods / Smash Plugins (GitHub) Deep Scan ----------------

        public static List<string> FetchGitHubReleaseAssets(string fullRepoName)
        {
            if (GhReleaseAssetsHookForTest != null)
                return GhReleaseAssetsHookForTest(fullRepoName) ?? new List<string>();
            var assets = new List<string>();
            if (string.IsNullOrWhiteSpace(fullRepoName) || !fullRepoName.Contains("/")) return assets;
            try
            {
                string url = "https://api.github.com/repos/" + fullRepoName.Trim('/') + "/releases/latest";
                string body = GitHubApiCacheV169.GetString(url, 8000);   // v1.6.9

                foreach (Match m in Regex.Matches(body, "\"_?name\"\\s*:\\s*\"([^\"]+\\.(?:nro|ovl|zip|7z|nsp|kip))\"", RegexOptions.IgnoreCase))
                {
                    string n = m.Groups[1].Value.Trim();
                    if (n.Length > 0 && !assets.Contains(n)) assets.Add(n);
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return assets;
        }

        public static DeepScanGhResult ScanGitHubMod(ComponentRow row, ISwitchFs fs, CancellationToken ct, Action<int, int, string> onProgress)
        {
            var res = new DeepScanGhResult();
            if (row == null) { res.Error = "No mod selected."; return res; }

            var files = SourceLinks.DetectedFiles(row);
            string relPath = BinaryFingerprint.BinaryPathForRow(row);   // v2.2.29: multi-copy rows list several paths
            res.TargetFileName = files.Count > 0 ? Path.GetFileName(files[0].Replace('\\', '/')) : Path.GetFileName(relPath);
            if (string.IsNullOrEmpty(res.TargetFileName)) res.TargetFileName = (row.Component ?? "").Trim();

            if (onProgress != null) onProgress(1, 5, "Inspecting binary strings & symbols for " + res.TargetFileName + "…");
            if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }

            if (fs == null && FsHookForTest != null) fs = FsHookForTest();

            // 1. Deeper NRO/OVL string/symbol/URL extraction (up to 1 MB read-only)
            byte[] bin = null;
            if (fs != null && relPath.Length > 0)
            {
                try { bin = fs.ReadBytes(relPath, 1024 * 1024); }
                catch { bin = null; }
            }
            if (bin != null && bin.Length > 0)
            {
                string ascii = Encoding.ASCII.GetString(bin);
                foreach (Match um in Regex.Matches(ascii, @"https?://github.com/([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)", RegexOptions.IgnoreCase))
                {
                    string repo = um.Groups[1].Value.TrimEnd('/', '.');
                    if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo.Substring(0, repo.Length - 4);
                    if (!BinaryFingerprint.IsIgnoredRepo(repo) && !res.ExtractedUrls.Any(x => x.Equals(repo, StringComparison.OrdinalIgnoreCase)))
                    {
                        res.ExtractedUrls.Add(repo);
                        res.Signals.Add("Embedded GitHub URL: " + repo);
                    }
                }
                // Extract probable plugin/overlay symbol tokens (lib*.nro, *.ovl, cargo/rust crate paths)
                foreach (Match sm in Regex.Matches(ascii, @"(?:lib[a-z0-9_]{3,36}.nro|[a-z0-9_-]{3,36}.ovl|src/lib.rs|/[a-z0-9_-]{4,30}/src/)", RegexOptions.IgnoreCase))
                {
                    string tok = sm.Value.Trim('/');
                    if (tok.EndsWith("/src", StringComparison.OrdinalIgnoreCase)) tok = tok.Substring(0, tok.Length - 4);
                    if (tok.Length >= 4 && !res.ExtractedSymbols.Any(x => x.Equals(tok, StringComparison.OrdinalIgnoreCase)))
                    {
                        res.ExtractedSymbols.Add(tok);
                        if (res.ExtractedSymbols.Count <= 5) res.Signals.Add("Binary symbol: " + tok);
                    }
                }
            }

            if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
            if (onProgress != null) onProgress(2, 5, "Searching GitHub repositories…");

            // 2. Build queries & search GitHub
            var queries = new List<string>();
            Action<string> addQ = q =>
            {
                string c = (q ?? "").Trim();
                if (c.Length < 2) return;
                if (!queries.Any(x => x.Equals(c, StringComparison.OrdinalIgnoreCase))) queries.Add(c);
            };
            addQ(GitHubRepoSearch.QueryForRow(row));
            string stem = Path.GetFileNameWithoutExtension(res.TargetFileName ?? "");
            if (stem.Length >= 3) addQ(GitHubRepoSearch.NormalizeQuery(stem));   // v2.2.29: drop renderer suffixes
            foreach (var u in res.ExtractedUrls.Take(2)) addQ(u);
            foreach (var s in res.ExtractedSymbols.Take(2)) addQ(GitHubRepoSearch.NormalizeQuery(s));
            res.Queries.AddRange(queries);

            var byRepo = new Dictionary<string, DeepScanGhCandidate>(StringComparer.OrdinalIgnoreCase);

            // Seed direct URL matches first
            foreach (var u in res.ExtractedUrls)
            {
                byRepo[u] = new DeepScanGhCandidate
                {
                    Repo = new GhRepoCandidate { FullName = u, Description = "Found directly inside binary strings" },
                    Confidence = 88,
                    MatchReasons = new List<string> { "Embedded GitHub URL" }
                };
            }

            foreach (var q in queries.Take(3))
            {
                if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                GhSearchResult sr = GhSearchHookForTest != null ? GhSearchHookForTest(q) : GitHubRepoSearch.Search(q);
                if (sr == null || !sr.Ok || sr.Items == null) continue;
                foreach (var item in sr.Items)
                {
                    if (item == null || string.IsNullOrEmpty(item.FullName) || BinaryFingerprint.IsIgnoredRepo(item.FullName)) continue;
                    DeepScanGhCandidate dc;
                    if (!byRepo.TryGetValue(item.FullName, out dc))
                    {
                        dc = new DeepScanGhCandidate { Repo = item, Confidence = Math.Max(30, item.Confidence) };
                        byRepo[item.FullName] = dc;
                    }
                    else
                    {
                        dc.Repo = item;
                    }
                }
            }

            if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
            if (onProgress != null) onProgress(4, 5, "Checking GitHub release assets for filename matches…");

            // 3. Check latest release assets for top candidates
            string targetLow = (res.TargetFileName ?? "").ToLowerInvariant();
            string stemLow = (stem ?? "").ToLowerInvariant();
            foreach (var dc in byRepo.Values.Take(6))
            {
                if (ct.IsCancellationRequested) { res.Cancelled = true; return res; }
                var reasons = new List<string>(dc.MatchReasons);
                int score = dc.Confidence;

                string repoLow = (dc.Repo.FullName ?? "").ToLowerInvariant();
                if (stemLow.Length >= 3 && repoLow.Contains(stemLow.Replace("lib", "").Trim('_', '-')))
                {
                    score = Math.Max(score, 62);
                    if (!reasons.Contains("Repo name match")) reasons.Add("Repo name match");
                }
                foreach (var sym in res.ExtractedSymbols)
                {
                    string symStem = Path.GetFileNameWithoutExtension(sym).ToLowerInvariant();
                    if (symStem.Length >= 4 && repoLow.Contains(symStem))
                    {
                        score = Math.Max(score, 78);
                        if (!reasons.Contains("Binary symbol match")) reasons.Add("Binary symbol match");
                    }
                }

                var assets = FetchGitHubReleaseAssets(dc.Repo.FullName);
                foreach (var a in assets)
                {
                    string aLow = (a ?? "").ToLowerInvariant();
                    if (targetLow.Length > 0 && aLow == targetLow)
                    {
                        dc.MatchedAsset = a;
                        score = Math.Max(score, 95);
                        reasons.Insert(0, "Exact release asset: " + a);
                        break;
                    }
                    if (stemLow.Length >= 4 && aLow.Contains(stemLow))
                    {
                        dc.MatchedAsset = a;
                        score = Math.Max(score, 84);
                        reasons.Insert(0, "Release asset match: " + a);
                        break;
                    }
                }

                dc.Confidence = Math.Min(100, score);
                dc.Repo.Confidence = dc.Confidence;
                if (reasons.Count == 0) reasons.Add("GitHub search match");
                dc.MatchReasons = reasons;
            }

            if (onProgress != null) onProgress(5, 5, "Deep scan complete.");
            res.Candidates = byRepo.Values.OrderByDescending(x => x.Confidence).ThenByDescending(x => x.Repo.Stars).Take(8).ToList();
            res.Summary = res.Signals.Count > 0
                ? ("Extracted " + res.Signals.Count + " binary signal" + (res.Signals.Count == 1 ? "" : "s") + " · " + res.Candidates.Count + " deep candidate" + (res.Candidates.Count == 1 ? "" : "s"))
                : ("Checked GitHub repos & release assets · " + res.Candidates.Count + " deep candidate" + (res.Candidates.Count == 1 ? "" : "s"));
            return res;
        }
    }
}
