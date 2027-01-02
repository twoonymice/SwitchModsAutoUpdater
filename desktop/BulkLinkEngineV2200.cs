// v2.2.0 (Eric): candidate lists, Quick / Deep scans, Unlink mode scoring and link profiles for the bulk Link Sources dialog.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchAutoUpdater
{
    public class BulkCandV2200
    {
        public string Title = "", Author = "", Url = "", MatchType = "", Hints = "";
        public int Confidence;
        public bool CachedV226;   // v2.2.6 runtime only
        public bool ProvisionalV2217;   // v2.2.17: cached by an earlier scoring version, refreshing in the background
        public GbSearchCandidate Gb;
        public BulkLinkCandidateV1420 Save;
        public string Key { get { return Save != null ? Save.LinkTarget ?? "" : Url; } }
    }

    public static partial class BulkLinkEngineV2125
    {
        public const string Quick = "Quick Scan", Deep = "Deep Scan", Auto = "Auto";
        // Test hook: (row, mode, page) -> candidates.
        public static Func<ComponentRow, string, int, List<BulkCandV2200>> ScanHookForTestV2200 = null;

        public static BulkCandV2200 FromGb(ComponentRow row, GbSearchCandidate c, int conf, string type, string hints)
        {
            string url = !string.IsNullOrEmpty(c.ProfileUrl) ? c.ProfileUrl : "https://gamebanana.com/mods/" + c.ModId;
            return new BulkCandV2200 { Gb = c, Title = c.Name ?? "", Author = c.Author ?? "", Url = url, Confidence = conf, MatchType = type, Hints = hints ?? "",
                Save = new BulkLinkCandidateV1420 { Row = row, IsGameBanana = true, Gb = c, CandidateName = c.Name, LinkTarget = c.ModId, Url = url, Confidence = conf } };
        }

        static BulkCandV2200 FromGh(ComponentRow row, BulkLinkCandidateV1420 s, string type, string hints)
        {
            s.Row = row;
            if (string.IsNullOrEmpty(s.Url)) s.Url = s.LinkTarget.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? s.LinkTarget : "https://github.com/" + s.LinkTarget;
            return new BulkCandV2200 { Save = s, Title = string.IsNullOrEmpty(s.CandidateName) ? s.LinkTarget : s.CandidateName, Url = s.Url,
                Author = s.LinkTarget.Contains("/") && !s.LinkTarget.StartsWith("http") ? s.LinkTarget.Split('/')[0] : "",
                Confidence = Math.Max(0, Math.Min(100, s.Confidence)), MatchType = type, Hints = hints ?? "" };
        }

        static BulkCandV2200 Gh(ComponentRow row, string repo, int conf, string type, string hints)
        {
            return FromGh(row, new BulkLinkCandidateV1420 { CandidateName = repo, LinkTarget = repo, Confidence = Math.Min(100, conf) }, type, hints);
        }


        // v2.2.18 (Eric): a Deep Scan whose best candidate is weak, path-only and low-confidence is not shown as a pick.
        public const int NoReliableMatchBelowV2218 = 60;
        public const string NoReliableMatchNoteV2218 = "No reliable match found. The closest candidates only share generic file paths, so none is shown as the source. Open Details to view the candidates.";

        // v2.2.29: a known source that names this row's file as a published or bundled member is reliable evidence.

        // v2.2.29: several suggestions can share one source (PPSSPP_GL / PPSSPP_GLES2 / PPSSPP.nro).
        // Merging keeps only the last member, so check every suggestion for that source.
        public static bool AnySuggestedMemberMatchesV2229(ComponentRow row, string repo)
        {
            if (row == null || string.IsNullOrEmpty(repo)) return false;
            try
            {
                foreach (var s in SourceLinks.Suggestions(SourceLinks.RowKey(row), row.Component))
                    if (s.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase) && MemberFileMatchesRowV2229(row, s.MemberFile))
                        return true;
            }
            catch { }
            return false;
        }


        // v2.2.31: keep the suggested member that matches this row, not whichever suggestion was merged last.
        public static string MatchingMemberForRowV2231(ComponentRow row, string repo, string current)
        {
            if (MemberFileMatchesRowV2229(row, current)) return current ?? "";
            try
            {
                foreach (var s in SourceLinks.Suggestions(SourceLinks.RowKey(row), row.Component))
                    if ((repo ?? "").Equals(s.Repo, StringComparison.OrdinalIgnoreCase) && MemberFileMatchesRowV2229(row, s.MemberFile))
                        return s.MemberFile;
            }
            catch { }
            return "";
        }

        // v2.2.31: boost only when exactly one suggested repo matches this row's file,
        // and the binary fingerprint does not point at a different source.
        public static bool MemberBoostUnambiguousV2231(ComponentRow row, string repo, FingerprintResult fp)
        {
            var repos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var s in SourceLinks.Suggestions(SourceLinks.RowKey(row), row.Component))
                    if (MemberFileMatchesRowV2229(row, s.MemberFile) && !string.IsNullOrEmpty(s.Repo))
                        repos.Add(s.Repo);
            }
            catch { }
            if (repos.Count > 1) return false;
            if (repos.Count == 1 && !repos.Contains(repo ?? "")) return false;
            if (fp != null && fp.Ok && fp.CandidateSources != null && fp.CandidateSources.Count > 0)
            {
                bool agrees = fp.CandidateSources.Any(c => c.Repo != null && c.Repo.Equals(repo ?? "", StringComparison.OrdinalIgnoreCase));
                if (!agrees) return false;
            }
            return true;
        }

        public static bool MemberFileMatchesRowV2229(ComponentRow row, string memberFile)
        {
            if (row == null || string.IsNullOrEmpty(memberFile)) return false;
            string want = Path.GetFileName(memberFile.Replace('\\', '/')).Trim();
            if (want.Length == 0) return false;
            foreach (var f in SourceLinks.DetectedFiles(row))
                if (string.Equals(Path.GetFileName((f ?? "").Replace('\\', '/')), want, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static bool IsNoReliableMatchV2218(List<BulkCandV2200> list)
        {
            if (list == null || list.Count == 0) return false;
            var c = list[0];
            if ((c.MatchType ?? "") != Deep) return false;
            string h = c.Hints ?? "";
            bool strongProof = h.IndexOf("checksums", StringComparison.OrdinalIgnoreCase) >= 0
                || h.IndexOf("CRC32 verified", StringComparison.OrdinalIgnoreCase) >= 0
                || h.IndexOf("GameBanana ID", StringComparison.OrdinalIgnoreCase) >= 0;
            // v2.2.22: fighter, mod-type, or stage mismatch without strong content proof is never a reliable pick.
            if (!strongProof)
            {
                if (Regex.IsMatch(h, @"(?:fighter|type|stage):[^·]*✗", RegexOptions.IgnoreCase))
                    return true;
                if (h.IndexOf("textures differ visually ✗", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                if (c.Confidence <= 60 && (h.IndexOf("file list differs ✗", StringComparison.OrdinalIgnoreCase) >= 0 || h.IndexOf("files differ ✗", StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
                if (c.Confidence < NoReliableMatchBelowV2218
                    && (h.IndexOf("variant missing ✗", StringComparison.OrdinalIgnoreCase) >= 0 || h.IndexOf("variant differs ✗", StringComparison.OrdinalIgnoreCase) >= 0)
                    && h.IndexOf("author ✓", StringComparison.OrdinalIgnoreCase) < 0
                    && h.IndexOf("file name ✓", StringComparison.OrdinalIgnoreCase) < 0)
                    return true;
            }
            if (c.Confidence >= NoReliableMatchBelowV2218) return false;
            bool weak = h.IndexOf("weak", StringComparison.OrdinalIgnoreCase) >= 0 || h.IndexOf("path only", StringComparison.OrdinalIgnoreCase) >= 0;
            // v2.2.18: under 50% with no title, author, checksum, or ID support is not reliable even if the hint omits "weak".
            if (!weak && c.Confidence < 50) weak = true;
            if (!weak) return false;
            if (strongProof) return false;
            if (h.IndexOf("title ✓", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (h.IndexOf("author ✓", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (h.IndexOf("image match", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // v2.2.29: a non-strong image match (no ✓) does not rescue a weak path-only pick under 60%
                // when the title and author do not agree. A strong image match (✓) still keeps the pick.
                bool strongImage = Regex.IsMatch(h, @"image match \(\d+%\) ✓", RegexOptions.IgnoreCase);
                bool pathOnlyWeak = h.IndexOf("paths only", StringComparison.OrdinalIgnoreCase) >= 0
                    || h.IndexOf("weak", StringComparison.OrdinalIgnoreCase) >= 0;
                if (strongImage || !pathOnlyWeak || c.Confidence >= NoReliableMatchBelowV2218) return false;
                if (h.IndexOf("title ✓", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                if (h.IndexOf("author ✓", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }
            return true;
        }

        public static void ChooseTopV2218(BulkLinkItemV2125 it, List<BulkCandV2200> list)
        {
            if (list == null || list.Count == 0) return;
            if (IsNoReliableMatchV2218(list)) { it.Save = null; it.Gb = null; it.Title = ""; it.Confidence = 0; it.Note = NoReliableMatchNoteV2218; return; }
            Choose(it, list[0]);
        }

        public static void Choose(BulkLinkItemV2125 it, BulkCandV2200 c)
        {
            it.Save = c.Save; it.Gb = c.Gb; it.Title = c.Title; it.Author = c.Author; it.Url = c.Url;
            if (!string.IsNullOrEmpty(c.Hints) && c.Hints.Contains("upload ambiguous: choose which GameBanana upload to use"))
                UploadMatchV2218.CleanCachedUploadHintsV2225(new List<BulkCandV2200> { c });
            it.Confidence = c.Confidence; it.MatchType = c.MatchType; it.Hints = c.Hints; it.Note = "";
            it.IsGameBanana = c.Save != null && c.Save.IsGameBanana;
        }

        public static List<BulkCandV2200> Candidates(ComponentRow row, string mode, int page, CancellationToken ct)
        {
            // v2.2.6: persistent scan result cache
            if (ScanHookForTestV2200 == null && LookupHookForTest == null && row != null)
            {
                bool staleV226;
                var hitV226 = ScanResultCacheV226.TryGet(row, mode, page, out staleV226);
                if (hitV226 != null)
                {
                    bool provV2217 = ScanResultCacheV226.LastHitProvisionalV2217;   // v2.2.17
                    foreach (var c in hitV226) { c.CachedV226 = true; if (provV2217) c.ProvisionalV2217 = true; }
                    ScanResultCacheV226.EnsureBackgroundRefreshV2217();
                    if (staleV226 && ScanResultCacheV226.BackgroundRefreshV226 != null && !LinkedStatusRule.IsLinked(row))   // v2.2.19: linked mods are never rescanned automatically
                        try { ScanResultCacheV226.BackgroundRefreshV226(row, mode); } catch { }
                    return hitV226;
                }
                RateLimitRetryV2221.BeginScan();   // v2.2.21: include rate limits hit while reading hints
                List<BulkCandV2200> freshV226;
                try { freshV226 = CandidatesUncachedV226(row, mode, page, ct); }
                finally
                {
                    if (RateLimitRetryV2221.Current != null) RateLimitRetryV2221.EndScan(null);
                    RateLimitRetryV2221.StoreFor(row, RateLimitRetryV2221.LastCompleted);
                }
                if (WifiLimitV2212.IsFull) ct.ThrowIfCancellationRequested();
                ScanResultCacheV226.Put(row, mode, page, freshV226);
                return freshV226;
            }
            return CandidatesUncachedV226(row, mode, page, ct);
        }

        static List<BulkCandV2200> CandidatesUncachedV226(ComponentRow row, string mode, int page, CancellationToken ct)
        {
            if (ScanHookForTestV2200 != null) return ScanHookForTestV2200(row, mode, page) ?? new List<BulkCandV2200>();
            if (LookupHookForTest != null)
            {
                var h = LookupHookForTest(row);
                if (h == null || !h.HasMatch) return new List<BulkCandV2200>();
                return new List<BulkCandV2200> { new BulkCandV2200 { Save = h.Save, Gb = h.Gb, Title = h.Title, Author = h.Author, Url = h.Url, Confidence = h.Confidence, MatchType = h.MatchType } };
            }
            bool deep = mode == Deep;
            if (!CategoryBulkLinkV1420.UsesGameBanana(row)) return WithGate(() => GitHubCandidates(row, deep, page, ct), ct);
            var hints = SourceRankerV2200.Inspect(row, deep);
            var list = WithGate(() => SourceRankerV2200.Scan(hints, deep, page, ct), ct);
            var mappedV2212 = list.Select(c => FromGb(row, c.Gb, c.Confidence, deep ? Deep : Quick, c.HintText)).ToList();
            if (deep && page == 1) WifiLimitV2212.Attach(mappedV2212, hints.WifiLimitV2212);
            return mappedV2212;
        }

        static List<BulkCandV2200> GitHubCandidates(ComponentRow row, bool deep, int page, CancellationToken ct)
        {
            string type = deep ? Deep : Quick;
            var res = new List<BulkCandV2200>();
            Action<BulkCandV2200> add = c =>
            {
                if (string.IsNullOrEmpty(c.Key)) return;
                var old = res.FirstOrDefault(x => string.Equals(x.Key, c.Key, StringComparison.OrdinalIgnoreCase));
                if (old == null) res.Add(c); else if (c.Confidence > old.Confidence) { res.Remove(old); res.Add(c); }
            };
            FingerprintResult fp = null;
            try { fp = BinaryFingerprint.InspectRow(row); } catch { }
            string file = Path.GetFileName((row.SwitchPath ?? "").Replace('\\', '/'));
            if (page <= 1)
            {
                try
                {
                    foreach (var m in BinaryFingerprint.MergeSuggestions(SourceLinks.Suggestions(SourceLinks.RowKey(row), row.Component), fp))
                    {
                        if (string.IsNullOrEmpty(m.Repo) || BinaryFingerprint.IsIgnoredRepo(m.Repo)) continue;
                            int confV2229 = m.Confidence;
                            string hintV2229 = m.FromFingerprint ? "binary fingerprint ✓" : "known source ✓";
                            string memberV2231 = MatchingMemberForRowV2231(row, m.Repo, m.MemberFile);
                            if (memberV2231.Length > 0 && MemberBoostUnambiguousV2231(row, m.Repo, fp))
                            {
                                confV2229 = Math.Max(confV2229, 88);
                                hintV2229 += " · bundled/published member file ✓";
                            }
                            add(FromGh(row, new BulkLinkCandidateV1420 { CandidateName = m.Label, LinkTarget = m.Repo, Confidence = confV2229, Mode = m.Mode, BundleId = m.BundleId, MemberFile = memberV2231.Length > 0 ? memberV2231 : m.MemberFile },
                                type, hintV2229));
                    }
                }
                catch { }
                // v2.2.25: GitHub component database lookup (never overrides existing catalog/known sources).
                if (res.Count == 0 || res.Max(x => x.Confidence) < 95)
                {
                    try
                    {
                        var ghDb = ModMatchDbV2225.TryMatchGitHub(row);
                        if (ghDb != null && !string.IsNullOrEmpty(ghDb.Repo) && !BinaryFingerprint.IsIgnoredRepo(ghDb.Repo))
                            add(Gh(row, ghDb.Repo, ghDb.Sha256Verified ? 98 : 95, type,
                                ghDb.Sha256Verified ? "component database (SHA-256 verified) ✓" : "component database (CRC32 verified) ✓"));
                    }
                    catch { }
                }
            }
            string q = GitHubRepoSearch.QueryForRow(row);
            if (fp != null && fp.Ok && !string.IsNullOrEmpty(fp.ImprovedSearchQuery)) q = fp.ImprovedSearchQuery;
            ct.ThrowIfCancellationRequested();
            if (page <= 1)
            {
                try
                {
                    var sr = GitHubRepoSearch.Search(q);
                    if (sr != null && sr.Ok)
                        foreach (var g in GitHubCandidateScore.Rank(sr.Items, row.Component, file, fp))
                            if (!BinaryFingerprint.IsIgnoredRepo(g.FullName)) add(Gh(row, g.FullName, g.Confidence, type, "GitHub search"));
                }
                catch { }
            }
            if (deep && page <= 1)
            {
                try
                {
                    var d = DeepScanEngineV1423.ScanGitHubMod(row, null, ct, null);
                    foreach (var dc in d.Candidates)
                        if (dc != null && dc.Repo != null && !string.IsNullOrEmpty(dc.Repo.FullName))
                            add(Gh(row, dc.Repo.FullName, dc.Confidence, type, string.Join(" · ", dc.MatchReasons.ToArray())));
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
            // Browse Mods search for Deep Scan and for further pages (GitHub search is tightly rate limited).
            if (deep || page > 1)
            {
                try
                {
                    string bq = SourceRankerV2200.Clean(row.Component);
                    string body = PopularModsV1421.HttpGet(PopularSearchV1427.GhSearchUrl(bq) + "&page=" + Math.Max(1, page), true);
                    var items = GitHubRepoSearch.Parse(body);
                    for (int i = 0; i < items.Count && i < 20; i++)
                    {
                        var g = items[i];
                        if (BinaryFingerprint.IsIgnoredRepo(g.FullName)) continue;
                        int conf = GitHubCandidateScore.ScoreCandidate(g, row.Component, file, fp);
                        if (page <= 1 && i < 3 && conf >= 40) conf += i == 0 ? 8 : 4;
                        add(Gh(row, g.FullName, conf, type, "Browse search #" + ((Math.Max(1, page) - 1) * 60 + i + 1)));
                    }
                }
                catch { }
            }
            return res.OrderByDescending(c => c.Confidence).ToList();
        }

        public static BulkLinkItemV2125 ScanItem(ComponentRow row, string mode, CancellationToken ct)
        {
            var it = new BulkLinkItemV2125 { Row = row, IsGameBanana = CategoryBulkLinkV1420.UsesGameBanana(row) };
            FillNames(it, row);
            try
            {
                var list = Candidates(row, mode == Auto ? Quick : mode, 1, ct);
                // v2.2.8: opening the multi-mod Link Sources dialogs runs only Quick Scan. Deep Scan runs only when asked.
                // Earlier Deep Scan results already in the scan cache are shown instead of a new Quick Scan.
                if (mode == Auto && ScanHookForTestV2200 == null && LookupHookForTest == null && row != null)
                {
                    bool staleDeepV228;
                    var deepHitV228 = ScanResultCacheV226.TryGet(row, Deep, 1, out staleDeepV228);
                    if (deepHitV228 != null && deepHitV228.Count > 0)
                    {
                        bool provDeepV2217 = ScanResultCacheV226.LastHitProvisionalV2217;   // v2.2.17
                        foreach (var c in deepHitV228) { c.CachedV226 = true; if (provDeepV2217) c.ProvisionalV2217 = true; }
                        ScanResultCacheV226.EnsureBackgroundRefreshV2217();
                        if (staleDeepV228 && ScanResultCacheV226.BackgroundRefreshV226 != null && !LinkedStatusRule.IsLinked(row))   // v2.2.19
                            try { ScanResultCacheV226.BackgroundRefreshV226(row, Deep); } catch { }
                        list = deepHitV228;
                    }
                }
                it.Candidates = list;
                it.WifiLimitV2212 = WifiLimitV2212.Of(list);
                it.WifiLimitKnownV2212 = mode == Deep || it.WifiLimitV2212 != null;
                if (list.Count > 0) ChooseTopV2218(it, list);
                else it.Note = it.IsGameBanana ? "No GameBanana match" : "No GitHub source found";
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { it.Note = "Scan failed: " + ex.Message; }
            return it;
        }

        // ---------------- Unlink mode ----------------
        public static bool IsUserLinked(ComponentRow r)
        {
            if (r == null) return false;
            try
            {
                if (r.IsCosmeticMod) { GbModMapping m; return SourceLinkSnapshotV189.Mappings().TryGetValue(GbLinkHelper.FolderOf(r), out m) && m != null; }
                return SourceLinks.HasCustom(SourceLinks.RowKey(r));
            }
            catch { return false; }
        }

        public static BulkLinkItemV2125 LinkedItem(ComponentRow row, string mode, CancellationToken ct)
        {
            var it = new BulkLinkItemV2125 { Row = row, IsGameBanana = row.IsCosmeticMod, MatchType = "Current link" };
            FillNames(it, row);
            BulkCandV2200 cur;
            if (row.IsCosmeticMod)
            {
                GbModMapping m;
                if (!GameBananaClient.LoadMappings().TryGetValue(GbLinkHelper.FolderOf(row), out m) || m == null) { it.Note = "Not linked"; return it; }
                var gb = new GbSearchCandidate { ModId = m.ModId, Name = string.IsNullOrEmpty(m.Name) ? "GameBanana #" + m.ModId : m.Name,
                    ProfileUrl = string.IsNullOrEmpty(m.Url) ? "https://gamebanana.com/mods/" + m.ModId : m.Url };
                var rc = new RankedCandidateV2200 { Gb = gb };
                bool deep = mode == Deep;
                var h = SourceRankerV2200.Inspect(row, deep);
                if (SourceRankerV2200.Enabled && (mode != Auto || string.IsNullOrEmpty(m.Name)))
                {
                    try
                    {
                        var found = WithGate(() => SourceRankerV2200.Scan(h, deep, 1, ct), ct).FirstOrDefault(x => x.Gb.ModId == m.ModId);
                        if (deep) { it.WifiLimitV2212 = h.WifiLimitV2212; it.WifiLimitKnownV2212 = true; }
                        if (found != null) rc = found;
                        else if (deep && SourceRankerV2200.HttpHookForTest == null)
                        {
                            var p = GameBananaClient.FetchProfile(m.ModId, true);
                            if (p != null) rc = SourceRankerV2200.FromProfile(p);
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
                SourceRankerV2200.Score(h, rc);
                cur = FromGb(row, rc.Gb, rc.Confidence, "Current link", rc.HintText);
            }
            else
            {
                CustomSource cs;
                if (!SourceLinks.LoadCustom().TryGetValue(SourceLinks.RowKey(row), out cs) || cs == null) { it.Note = "Not linked"; return it; }
                string repo = cs.Repo ?? "";
                string name = repo.TrimEnd('/').Split('/').Last();
                bool ex;
                double sim = GameBananaDiscovery.TitleSimilarity(row.Component ?? "", name.Replace('-', ' ').Replace('_', ' '), out ex);
                int conf = ex ? 95 : (int)Math.Round(20 + 70 * sim);
                cur = Gh(row, repo, conf, "Current link", ex ? "exact title ✓" : sim >= 0.5 ? "title ✓" : "");
                if (mode != Auto)
                {
                    try
                    {
                        var found = Candidates(row, mode, 1, ct).FirstOrDefault(x => string.Equals(x.Key, repo, StringComparison.OrdinalIgnoreCase));
                        if (found != null) { cur.Confidence = found.Confidence; cur.Hints = found.Hints; }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
            }
            Choose(it, cur);
            return it;
        }

        public static bool Unlink(ComponentRow r)
        {
            try
            {
                if (r.IsCosmeticMod)
                {
                    var map = GameBananaClient.LoadMappings();
                    if (!map.Remove(GbLinkHelper.FolderOf(r))) return false;
                    GameBananaClient.SaveMappings(map);
                    r.GameBananaId = ""; r.GameBananaUrl = "";
                    return true;
                }
                return SourceLinks.ResetCustom(SourceLinks.RowKey(r));
            }
            catch { return false; }
        }

        // Every newly shown mod is checked; hidden mods lose their check; a manual choice lasts while visible.
        public static void SyncChecks(IEnumerable<BulkLinkItemV2125> all, IEnumerable<BulkLinkItemV2125> shown)
        {
            var vis = new HashSet<BulkLinkItemV2125>(shown);
            foreach (var it in all)
            {
                bool v = vis.Contains(it);
                if (!v) it.Checked = false;
                else if (!it.WasShown) it.Checked = it.HasMatch;
                if (!it.HasMatch) it.Checked = false;
                it.WasShown = v;
            }
        }
    }

    // ---------------- link profiles ----------------
    public class LinkProfileV2200
    {
        public string Dir = "", Label = "";
        public DateTime When;
        public int Count;
        public bool Baseline;
        public string Title
        {
            get
            {
                return (Baseline ? "Original (first install) · " : "") + When.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    + (Baseline || Label.Length == 0 ? "" : " · " + Label) + " · " + Count + " link" + (Count == 1 ? "" : "s");
            }
        }
    }

    public static class LinkProfilesV2200
    {
        public const int Max = 10;
        static readonly string[] Names = { "gamebanana_mods.json", "custom_sources.json" };
        static readonly object gate = new object();
        static string Root { get { return Path.Combine(Program.BaseDir ?? ".", "link_profiles_v2200"); } }
        static string Live(string f) { return f == "custom_sources.json" ? SourceLinks.CustomPath : GameBananaClient.MappingPath; }

        static LinkProfileV2200 Read(string dir)
        {
            try
            {
                var l = File.ReadAllLines(Path.Combine(dir, "profile.txt"));
                var p = new LinkProfileV2200 { Dir = dir, Baseline = Path.GetFileName(dir) == "original" };
                p.When = new DateTime(long.Parse(l[0], CultureInfo.InvariantCulture));
                p.Label = l.Length > 1 ? l[1] : "";
                p.Count = l.Length > 2 ? int.Parse(l[2], CultureInfo.InvariantCulture) : 0;
                return p;
            }
            catch { return null; }
        }

        static void Write(string dir, string label, DateTime when, Func<string, string> src, int count)
        {
            Directory.CreateDirectory(dir);
            foreach (var f in Names) { string s = src(f); if (File.Exists(s)) File.Copy(s, Path.Combine(dir, f), true); }
            File.WriteAllLines(Path.Combine(dir, "profile.txt"), new[] { when.Ticks.ToString(CultureInfo.InvariantCulture), (label ?? "").Replace("\n", " "), count.ToString(CultureInfo.InvariantCulture) });
        }

        static int LiveCount()
        {
            int n = 0;
            try { n += GameBananaClient.LoadMappings().Count; } catch { }
            try { n += SourceLinks.LoadCustom().Count; } catch { }
            return n;
        }

        public static void EnsureBaseline()
        {
            lock (gate)
            {
                string dir = Path.Combine(Root, "original");
                if (File.Exists(Path.Combine(dir, "profile.txt"))) return;
                // A pending 2.1.25 undo snapshot is the earliest state we know.
                string old = Path.Combine(Program.BaseDir ?? ".", "bulk_link_undo_v2125");
                string marker = Path.Combine(old, "undo.txt");
                if (File.Exists(marker))
                {
                    int n = 0;
                    try { n = GameBananaClient.LoadMappings(Path.Combine(old, "gamebanana_mods.json")).Count; } catch { }
                    Write(dir, "Original", File.GetLastWriteTime(marker), f => Path.Combine(old, f), n);
                    return;
                }
                Write(dir, "Original", DateTime.Now, Live, LiveCount());
            }
        }

        static List<LinkProfileV2200> Rolling()
        {
            if (!Directory.Exists(Root)) return new List<LinkProfileV2200>();
            return Directory.GetDirectories(Root, "p_*").OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal).Select(Read).Where(p => p != null).ToList();
        }

        // Newest first, baseline last.
        public static List<LinkProfileV2200> List()
        {
            lock (gate)
            {
                var l = Rolling();
                var b = Read(Path.Combine(Root, "original"));
                if (b != null) l.Add(b);
                return l;
            }
        }

        public static LinkProfileV2200 Take(string label)
        {
            lock (gate)
            {
                EnsureBaseline();
                long seq = DateTime.UtcNow.Ticks;
                foreach (var d in Directory.GetDirectories(Root, "p_*"))
                {
                    long v; if (long.TryParse(Path.GetFileName(d).Substring(2), out v) && v >= seq) seq = v + 1;
                }
                string dir = Path.Combine(Root, "p_" + seq.ToString("D19", CultureInfo.InvariantCulture));
                Write(dir, label, DateTime.Now, Live, LiveCount());
                foreach (var old in Rolling().Skip(Max)) { try { Directory.Delete(old.Dir, true); } catch { } }
                return Read(dir);
            }
        }

        public static bool Restore(LinkProfileV2200 p)
        {
            if (p == null) return false;
            lock (gate)
            {
                if (!File.Exists(Path.Combine(p.Dir, "profile.txt"))) return false;
                // Read first: taking the safety snapshot may rotate this profile out.
                var data = Names.ToDictionary(f => f, f => { string s = Path.Combine(p.Dir, f); return File.Exists(s) ? File.ReadAllBytes(s) : null; });
                Take("Before switching to " + (p.Baseline ? "Original" : p.When.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture)));
                foreach (var f in Names)
                {
                    string dst = Live(f);
                    if (data[f] != null) File.WriteAllBytes(dst, data[f]);
                    else if (File.Exists(dst)) File.Delete(dst);
                }
                SourceLinkSnapshotV189.Invalidate();
                try { GameBananaDiscovery.ClearCaches(); } catch { }
                return true;
            }
        }
    }
}
