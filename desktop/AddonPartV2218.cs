// v2.2.18 (Eric): add-on / partial folders (for example "E.M.M.I. Ridley effects") that are one part of a
// main mod. They belong to the main mod's GameBanana page, often as a separate upload or subfolder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class AddonPartV2218
    {
        static readonly string[] PartWords = { "effects", "effect", "sfx", "ui", "css", "icons", "icon", "voice", "voices", "sound", "sounds", "music", "portrait", "portraits", "addon", "add-on", "extra", "extras", "part" };

        public static string Norm(string s)
        {
            s = (s ?? "").ToLowerInvariant();
            s = Regex.Replace(s, @"\(?c\d\d\)?|\bc\d\d\b", " ");
            s = Regex.Replace(s, "[^a-z0-9]+", " ").Trim();
            return Regex.Replace(s, @"\s+", " ");
        }

        // "e m m i ridley effects" -> base "e m m i ridley", part "effects". Empty part when not an add-on name.
        public static string PartOf(string folder)
        {
            string n = Norm(folder);
            foreach (var w in PartWords)
            {
                string ww = Norm(w);
                if (n.EndsWith(" " + ww) && n.Length > ww.Length + 2) return ww;
            }
            return "";
        }

        public static string BaseOf(string folder)
        {
            string n = Norm(folder);
            string p = PartOf(folder);
            if (p.Length == 0) return n;
            return n.Substring(0, n.Length - p.Length).Trim();
        }

        static string Compact(string s) { return Norm(s).Replace(" ", ""); }

        // True when the candidate page has an upload or top-level folder for this add-on part.
        public static bool PageHasPart(string modId, string folder)
        {
            if (string.IsNullOrEmpty(modId) || PartOf(folder).Length == 0) return false;
            string want = Compact(folder);
            string baseName = Compact(BaseOf(folder));
            try
            {
                var me = SkinIndexV228.EnsureRaw(modId);
                if (me == null || me.Uploads == null) return false;
                foreach (var u in me.Uploads)
                {
                    if (u == null) continue;
                    string un = Compact(Path.GetFileNameWithoutExtension(u.Name ?? ""));
                    if (un.Length > 0 && (un == want || (un.Contains(baseName) && un.Contains(Compact(PartOf(folder)))))) return true;
                    if (u.Raw == null) continue;
                    foreach (var raw in u.Raw)
                    {
                        if (string.IsNullOrEmpty(raw)) continue;
                        string p = raw.Replace('\\', '/');
                        int slash = p.IndexOf('/');
                        if (slash <= 0) continue;
                        string top = Compact(p.Substring(0, slash));
                        if (top == want || (top.Contains(baseName) && top.Contains(Compact(PartOf(folder))))) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        // Two installed folder names are parts of the same mod when their base names agree and at least one is an add-on part,
        // or when one name is the other plus extra words.
        public static bool RelatedNames(string a, string b)
        {
            string na = Norm(a), nb = Norm(b);
            if (na.Length == 0 || nb.Length == 0 || na == nb) return na == nb && na.Length > 0 && PartOf(a).Length > 0;
            string ba = BaseOf(a), bb = BaseOf(b);
            if (ba.Length < 3 || bb.Length < 3) return false;
            if (ba == bb) return true;
            if (PartOf(a).Length > 0 && (nb == ba || nb.StartsWith(ba + " ") || ba.StartsWith(nb + " "))) return true;
            if (PartOf(b).Length > 0 && (na == bb || na.StartsWith(bb + " ") || bb.StartsWith(na + " "))) return true;
            return false;
        }

        // Deep Scan: link an add-on folder to the page that carries that part.
        public static List<RankedCandidateV2200> ApplyToScan(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            return ApplyToScan(h, ranked, System.Threading.CancellationToken.None);
        }

        public static List<RankedCandidateV2200> ApplyToScan(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, System.Threading.CancellationToken ct)
        {
            if (h == null) return ranked;
            if (ranked == null) ranked = new List<RankedCandidateV2200>();
            string folder = h.Folder.Length > 0 ? h.Folder : h.Display;
            if (SkinFileMatchV226.ListsHookForTest != null && PageHookForTest == null && RelatedFilesV2218.PageHookForTest == null) return ranked;
            if (PageHookForTest != null && RelatedFilesV2218.PageHookForTest == null)
                return ranked.Count == 0 ? ranked : ApplyLegacy(h, ranked);
            // Older self-tests use their own libraries and mappings.
            if (Program.SelfTestRunV1422 && RelatedFilesV2218.PageHookForTest == null && MappingsHookForTest == null)
                return ranked.Count == 0 ? ranked : ApplyLegacy(h, ranked);

            bool addon = PartOf(folder).Length > 0;
            Dictionary<string, long> files = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (h.TreeV226 != null) files = RelatedFilesV2218.Set(h.TreeV226.AllFiles());
                else if (RelatedFilesV2218.LocalHookForTest != null) files = RelatedFilesV2218.FolderFiles(folder, h.Dir);
            }
            catch { }

            var linked = RelatedFilesV2218.Discover(h, folder, files);
            var rejected = new HashSet<string>();
            int examined = 0;
            foreach (var lp in linked)
            {
                ct.ThrowIfCancellationRequested();
                if (examined >= 3) break;
                // A merely similar installed name is only a weak suggestion: require cached evidence unless it is the exact sibling.
                var existing = ranked.FirstOrDefault(c => c != null && c.Gb != null && c.Gb.ModId == lp.Id);
                var page = examined == 0 || lp.Priority >= 80 ? RelatedFilesV2218.PageForScan(lp.Id) : RelatedFilesV2218.CachedPage(lp.Id);
                if (lp.Priority < 75)
                {
                    bool evidence = page.Any(x => RelatedFilesV2218.NameMatchesUpload(x, folder));
                    var bu = RelatedFilesV2218.BestUpload(files, page);
                    if (bu != null && RelatedFilesV2218.Coverage(files, bu.Files) >= 0.9) evidence = true;
                    if (!evidence) continue;
                }
                examined++;

                // The matching upload is the one whose file list or name corresponds to this folder.
                var upload = RelatedFilesV2218.MatchingUpload(files, page, folder);
                if (upload == null) upload = page.FirstOrDefault(x => RelatedFilesV2218.NameMatchesUpload(x, folder));

                int crc = 0;
                double cov = upload != null ? RelatedFilesV2218.Coverage(files, upload.Files) : 0;
                if (files.Count > 0)
                {
                    // If the cached page has uploads without file lists, read the most likely one cheaply.
                    if (upload == null && page.Count > 0 && !page.Any(x => x.Files.Count > 0))
                    {
                        foreach (var x in page.Take(3))
                        {
                            var read = RelatedFilesV2218.WithHeaders(x, true);
                            if (read != null && RelatedFilesV2218.Coverage(files, read.Files) > cov)
                            {
                                upload = read;
                                cov = RelatedFilesV2218.Coverage(files, read.Files);
                            }
                            if (cov >= 0.9) break;
                        }
                    }
                    if (upload != null && (cov >= 0.9 || upload.Files.Count == 0))
                    {
                        if (upload.Crcs.Count == 0 || upload.Files.Count == 0) upload = RelatedFilesV2218.WithHeaders(upload, true);
                        cov = RelatedFilesV2218.Coverage(files, upload.Files);
                        if (cov >= 0.9) crc = RelatedFilesV2218.VerifyCrc(h, files, upload, ct);
                    }
                }

                bool knownFiles = files.Count > 0 && page.Any(x => x.Files.Count > 0);
                bool fileOk = files.Count > 0 && upload != null && cov >= 0.9;
                bool mismatch = crc < 0 || (knownFiles && !fileOk);
                if (!mismatch && files.Count > 0 && upload != null && upload.Files.Count > 0 && !fileOk) mismatch = true;

                var best = existing;
                bool inject = lp.Priority >= 75 || fileOk;
                if (best == null && inject)
                {
                    best = SourceRankerV2200.AddonCandidateV2218(lp.Id, lp.Name.Length > 0 ? lp.Name : lp.Folder);
                    ranked.Add(best);
                }
                if (best == null) continue;

                if (mismatch)
                {
                    rejected.Add(lp.Id);
                    best.Confidence = Math.Min(best.Confidence, 45);
                    best.Order = Math.Min(best.Order, best.Confidence);
                    string bad = crc < 0 ? "checksums differ from the main mod's upload" : "files differ from the main mod's upload";
                    if (!best.Hints.Contains(bad)) best.Hints.Insert(0, bad);
                    best.Gb.HintsV2200 = best.HintText;
                    continue;
                }

                // A folder found only through file similarity must not replace another mod whose checksums already verified.
                if (!addon && crc <= 0 && ranked.Any(c => c != best && c.Gb != null && c.Confidence == 100
                    && (c.HintText.Contains("checksums") || c.HintText.Contains("CRC32 verified")))) continue;

                string uploadName = upload != null && upload.Name.Length > 0 ? " (" + upload.Name + ")" : "";
                string hint = "add-on part of this mod's page ✓";
                if (crc > 0) hint = "add-on part of this mod's page ✓ files " + (crc == 2 ? "checksums match" : "CRC32 verified") + uploadName;
                else if (fileOk) hint = "add-on part of this mod's page ✓ files match upload" + uploadName;
                if (crc == 2 || (crc == 1 && fileOk))
                {
                    best.Confidence = crc == 2 ? 100 : Math.Max(best.Confidence, 98);
                    if (crc == 2) BigDownloadGateV2218.NoteVerified();
                }
                else best.Confidence = Math.Max(best.Confidence, 97);
                best.Order = Math.Max(400, ranked.Count > 0 ? ranked.Max(c => c.Order) + 1 : 400);
                if (!best.Hints.Contains(hint)) best.Hints.Insert(0, hint);
                best.Gb.HintsV2200 = best.HintText;
                foreach (var c in ranked)
                {
                    if (c == best || c.Gb == null) continue;
                    if (c.Confidence > best.Confidence)
                    {
                        c.Confidence = best.Confidence - 3;
                        c.Gb.HintsV2200 = c.HintText;
                    }
                    else if (c.Confidence == best.Confidence)
                    {
                        // Equal checksum proofs: keep the checksum evidence, but put the linked main page first.
                        if (!(c.HintText.Contains("checksums") || c.HintText.Contains("CRC32 verified")))
                        {
                            c.Confidence = best.Confidence - 3;
                            c.Gb.HintsV2200 = c.HintText;
                        }
                    }
                    c.Order = Math.Min(c.Order, best.Order - 1);
                }
                return ranked.OrderByDescending(c => c == best ? 1 : 0).ThenByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
            }

            if (ranked.Count == 0) return ranked;
            if (!addon) return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();

            // No linked main mod verified it: keep the existing search among the candidates that carry this part.
            var allowed = ranked.Where(c => c.Gb == null || !rejected.Contains(c.Gb.ModId)).ToList();
            var blocked = ranked.Where(c => c.Gb != null && rejected.Contains(c.Gb.ModId)).ToList();
            if (allowed.Count == 0) return ranked;
            var result = ApplyLegacy(h, allowed);
            if (blocked.Count == 0) return result;
            var combined = result.ToList();
            combined.AddRange(blocked);
            return combined;
        }

        static List<RankedCandidateV2200> ApplyLegacy(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || ranked == null || ranked.Count == 0) return ranked;
            string folder = h.Folder.Length > 0 ? h.Folder : h.Display;
            if (PartOf(folder).Length == 0) return ranked;
            if (SkinFileMatchV226.ListsHookForTest != null && PageHookForTest == null) return ranked;

            // A sibling main mod that is already linked tells us the page.
            string siblingId = SiblingLinkedId(h, folder);

            RankedCandidateV2200 best = null;
            foreach (var c in ranked)
            {
                if (c.Gb == null) continue;
                bool has = PageHookForTest != null ? PageHookForTest(c.Gb.ModId, folder) : PageHasPart(c.Gb.ModId, folder);
                if (!has && siblingId.Length > 0 && c.Gb.ModId == siblingId) has = true;
                if (!has) continue;
                if (best == null || c.Gb.ModId == siblingId) best = c;
                if (best.Gb.ModId == siblingId) break;
            }
            if (best == null) return ranked;
            if (best.Confidence < 100 || !best.HintText.Contains("checksums"))
            {
                best.Confidence = Math.Max(best.Confidence, 97);
            }
            best.Order = Math.Max(best.Order, 400);
            string hint = "add-on part of this mod's page ✓";
            if (!best.Hints.Contains(hint)) best.Hints.Insert(0, hint);
            best.Gb.HintsV2200 = best.HintText;
            foreach (var c in ranked)
            {
                if (c == best) continue;
                bool has = PageHookForTest != null ? PageHookForTest(c.Gb.ModId, folder) : PageHasPart(c.Gb.ModId, folder);
                if (has) continue;
                if (c.Confidence >= best.Confidence)
                {
                    c.Confidence = best.Confidence - 3;
                    c.Order = Math.Min(c.Order, c.Confidence);
                    c.Gb.HintsV2200 = c.HintText;
                }
                else c.Order = Math.Min(c.Order, best.Order - 1);
            }
            return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
        }

        public static Func<string, string, bool> PageHookForTest;
        public static Func<List<KeyValuePair<string, string>>> MappingsHookForTest;   // folder -> mod id

        static string SiblingLinkedId(ScanHintsV2200 h, string folder)
        {
            try
            {
                var maps = new List<KeyValuePair<string, string>>();
                if (MappingsHookForTest != null) maps = MappingsHookForTest();
                else
                    foreach (var kv in GameBananaClient.LoadMappings())
                        if (kv.Value != null) maps.Add(new KeyValuePair<string, string>(kv.Key, kv.Value.ModId ?? ""));
                string baseName = BaseOf(folder);
                foreach (var kv in maps)
                {
                    if (string.Equals(kv.Key, folder, StringComparison.OrdinalIgnoreCase)) continue;
                    if (BaseOf(kv.Key) == baseName && kv.Value.Length > 0) return kv.Value;
                }
            }
            catch { }
            return "";
        }
    }
}
