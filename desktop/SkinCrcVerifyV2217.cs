using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.17: CRC32 content verification and evidence-tier helpers for fighter skin Deep Scan.
    // Prevents same-fighter, same-resolution skins (identical paths and standard .nutexb/.bntx sizes)
    // from overriding strong Quick Scan name matches or reaching 99-100% without content proof.
    public static class SkinCrcVerifyV2217
    {
        public sealed class CrcVerifyResult
        {
            public int CrcChecked;
            public int CrcMatched;
            public int TextureCrcChecked;
            public int TextureCrcMatched;
            public int SizeMatched;
            public int DistinctiveSizeMatched;
            public bool ArchiveHasCrcs;
        }

        // Optional test hook overriding archive upload lookup (returns entries with Size + Crc32).
        public static Func<string, List<DeepFileMatchV2211.UploadIndex>> UploadsHookForTest;

        public const int MaxSampleFilesPerCandidate = 8;

        // v2.2.17: zero-cost check whether any cached RawFileList entry in the candidate's archive
        // starts with a wrapper folder matching the local mod folder name (e.g. "buffLoogi/fighter/luigi/...").
        public static bool ArchiveRootMatchesFolder(string modId, string localFolder)
        {
            if (string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(localFolder)) return false;
            if (SkinFileMatchV226.ListsHookForTest != null) return false;
            // Strip trailing slot tag like " (c04)" or " c04" or "(c01)"
            string clean = System.Text.RegularExpressions.Regex.Replace(localFolder.ToLowerInvariant(), @"\s*\(?c0\d\)?\s*", " ").Trim();
            clean = System.Text.RegularExpressions.Regex.Replace(clean, @"[^a-z0-9]+", "");
            if (clean.Length < 4) return false;
            try
            {
                var me = SkinIndexV228.GetMod(modId);   // v2.2.22: strictly zero-network cached lookup
                if (me == null || me.Uploads == null) return false;
                foreach (var u in me.Uploads)
                {
                    if (u == null || u.Raw == null) continue;
                    foreach (var rawPath in u.Raw)
                    {
                        if (string.IsNullOrEmpty(rawPath)) continue;
                        int slash = rawPath.IndexOf('/');
                        if (slash <= 0) slash = rawPath.IndexOf('\\');
                        if (slash <= 0) continue;
                        string top = rawPath.Substring(0, slash).ToLowerInvariant();
                        if (top == "fighter" || top == "ui" || top == "sound" || top == "stage" || top == "effect" || top == "ultimate" || top == "mods")
                            continue;
                        string topClean = System.Text.RegularExpressions.Regex.Replace(top, @"[^a-z0-9]+", "");
                        if (topClean.Length >= 4 && (topClean == clean || topClean.Contains(clean) || clean.Contains(topClean)))
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool IsStandardTextureFile(string normPath)
        {
            if (string.IsNullOrEmpty(normPath)) return false;
            string l = normPath.ToLowerInvariant();
            return l.EndsWith(".nutexb") || l.EndsWith(".bntx");
        }

        public static bool HasStrongNameEvidence(RankedCandidateV2200 c)
        {
            if (c == null) return false;
            string ht = c.HintText ?? "";
            if (ht.IndexOf("GameBanana ID", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (ht.IndexOf("exact title ✓", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (ht.IndexOf("title ✓", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (ht.IndexOf("author ✓", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static bool HasStrongContentProof(RankedCandidateV2200 c)
        {
            if (c == null) return false;
            string ht = c.HintText ?? "";
            return ht.IndexOf("checksums ✓", StringComparison.OrdinalIgnoreCase) >= 0
                || ht.IndexOf("CRC32 verified", StringComparison.OrdinalIgnoreCase) >= 0
                || ht.IndexOf("GameBanana ID", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Verify a sample of size-matched files of a skin candidate against the local mod via CRC32.
        // Returns null when no archive CRCs are available (e.g., offline path/size-only test or unreadable archive).
        public static CrcVerifyResult Verify(
            DeepFileMatchV2211.LocalCrcReaderV2217 reader,
            List<KeyValuePair<string, long>> local,
            RankedCandidateV2200 cand,
            CancellationToken ct)
        {
            if (reader == null || local == null || local.Count == 0 || cand == null || cand.Gb == null) return null;
            if (DeepFileMatchV2211.BudgetExpired) return null;
            // In offline skin tests using SkinFileMatchV226.ListsHookForTest (with no CRC hook), skip network CRC fetches.
            if ((SkinFileMatchV226.ListsHookForTest != null || (SourceRankerV2200.HttpHookForTest != null && SkinIndexV228.RangeHookForTest == null))
                && UploadsHookForTest == null && DeepFileMatchV2211.UploadsHookForTest == null)
                return null;

            List<DeepFileMatchV2211.UploadIndex> uploads = null;
            try
            {
                if (UploadsHookForTest != null) uploads = UploadsHookForTest(cand.Gb.ModId);
                else uploads = DeepFileMatchV2211.GetModUploads(cand.Gb.ModId, cand.Profile);
            }
            catch (OperationCanceledException) { throw; }
            catch { return null; }

            if (uploads == null || uploads.Count == 0) return null;

            // Map normalized local path -> actual relative path in reader.Files (for TryGetCrc).
            var localRelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (reader.Files != null)
            {
                foreach (var kv in reader.Files)
                {
                    string norm = SkinFileMatchV226.Normalize(kv.Key);
                    if (norm != null && !localRelMap.ContainsKey(norm))
                        localRelMap[norm] = kv.Key;
                }
            }

            // Find the upload with the best slotless size+CRC match against local files.
            CrcVerifyResult best = null;
            foreach (var u in uploads)
            {
                ct.ThrowIfCancellationRequested();
                if (u == null || u.Entries == null || u.Entries.Count == 0) continue;

                // Build slotless -> list of entries (prefer exact path match first).
                var exactMap = new Dictionary<string, DeepFileMatchV2211.ArcEntry>(StringComparer.OrdinalIgnoreCase);
                var slotMap = new Dictionary<string, List<DeepFileMatchV2211.ArcEntry>>(StringComparer.OrdinalIgnoreCase);
                bool anyCrc = false;
                foreach (var ae in u.Entries)
                {
                    if (ae == null || string.IsNullOrEmpty(ae.Path)) continue;
                    string norm = SkinFileMatchV226.Normalize(ae.Path);
                    if (norm == null) continue;
                    if (ae.HasCrc) anyCrc = true;
                    if (!exactMap.ContainsKey(norm)) exactMap[norm] = ae;
                    string sp = SkinFileMatchV226.Slotless(norm);
                    List<DeepFileMatchV2211.ArcEntry> list;
                    if (!slotMap.TryGetValue(sp, out list))
                    {
                        list = new List<DeepFileMatchV2211.ArcEntry>();
                        slotMap[sp] = list;
                    }
                    list.Add(ae);
                }
                if (!anyCrc) continue;

                // Collect local files whose path (slotless) and size match an archive entry with CRC32.
                var candidatesToCheck = new List<KeyValuePair<KeyValuePair<string, long>, List<uint>>>();
                int sizeHits = 0;
                int distHits = 0;
                foreach (var lkv in local)
                {
                    string norm = lkv.Key;
                    long lsz = lkv.Value;
                    if (lsz <= 0) continue;
                    var crcs = new List<uint>();
                    bool szMatched = false;

                    DeepFileMatchV2211.ArcEntry ex;
                    if (exactMap.TryGetValue(norm, out ex) && ex.Size == lsz)
                    {
                        szMatched = true;
                        if (ex.HasCrc && !crcs.Contains(ex.Crc32)) crcs.Add(ex.Crc32);
                    }
                    List<DeepFileMatchV2211.ArcEntry> sl;
                    if (slotMap.TryGetValue(SkinFileMatchV226.Slotless(norm), out sl))
                    {
                        foreach (var ae in sl)
                        {
                            if (ae.Size == lsz)
                            {
                                szMatched = true;
                                if (ae.HasCrc && !crcs.Contains(ae.Crc32)) crcs.Add(ae.Crc32);
                            }
                        }
                    }
                    if (szMatched)
                    {
                        sizeHits++;
                        if (!IsStandardTextureFile(norm)) distHits++;
                        if (crcs.Count > 0)
                            candidatesToCheck.Add(new KeyValuePair<KeyValuePair<string, long>, List<uint>>(lkv, crcs));
                    }
                }

                if (candidatesToCheck.Count == 0) continue;

                // v2.2.27: sample a balanced mix of non-texture files AND primary color/UI textures (.nutexb/.bntx)
                // so skins sharing a base rig/config (e.g. Movie Sonic vs Movie Shadow) cannot collide on 4 tiny shared files.
                var nonTex = candidatesToCheck
                    .Where(x => !IsStandardTextureFile(x.Key.Key))
                    .OrderBy(x => x.Key.Value < 1024 ? 1 : 0)
                    .ThenBy(x => x.Key.Value)
                    .Take(4)
                    .ToList();
                var texList = candidatesToCheck
                    .Where(x => IsStandardTextureFile(x.Key.Key) && x.Key.Value >= 1024 && x.Key.Value <= 8 * 1024 * 1024)
                    .OrderBy(x => {
                        string lk = x.Key.Key.ToLowerInvariant();
                        if (lk.Contains("_col.nutexb") || lk.Contains("chara_0_") || lk.Contains("chara_1_")) return 0;
                        return 1;
                    })
                    .ThenBy(x => x.Key.Value)
                    .Take(4)
                    .ToList();
                var ordered = new List<KeyValuePair<KeyValuePair<string, long>, List<uint>>>();
                ordered.AddRange(nonTex);
                ordered.AddRange(texList);
                if (ordered.Count < MaxSampleFilesPerCandidate)
                {
                    foreach (var extra in candidatesToCheck.OrderBy(x => x.Key.Value))
                    {
                        if (ordered.Count >= MaxSampleFilesPerCandidate) break;
                        if (!ordered.Contains(extra)) ordered.Add(extra);
                    }
                }

                int checkedCnt = 0;
                int matchedCnt = 0;
                int texChecked = 0;
                int texMatched = 0;
                foreach (var item in ordered)
                {
                    ct.ThrowIfCancellationRequested();
                    string rel;
                    if (!localRelMap.TryGetValue(item.Key.Key, out rel)) rel = item.Key.Key;
                    uint lcrc;
                    if (!reader.TryGetCrc(rel, out lcrc)) continue;
                    bool isTex = IsStandardTextureFile(item.Key.Key);
                    checkedCnt++;
                    if (isTex) texChecked++;
                    if (item.Value.Contains(lcrc))
                    {
                        matchedCnt++;
                        if (isTex) texMatched++;
                    }
                }

                var cur = new CrcVerifyResult
                {
                    CrcChecked = checkedCnt,
                    CrcMatched = matchedCnt,
                    TextureCrcChecked = texChecked,
                    TextureCrcMatched = texMatched,
                    SizeMatched = sizeHits,
                    DistinctiveSizeMatched = distHits,
                    ArchiveHasCrcs = true
                };
                if (best == null
                    || cur.TextureCrcMatched > best.TextureCrcMatched
                    || (cur.TextureCrcMatched == best.TextureCrcMatched && cur.CrcMatched > best.CrcMatched)
                    || (cur.TextureCrcMatched == best.TextureCrcMatched && cur.CrcMatched == best.CrcMatched && cur.SizeMatched > best.SizeMatched))
                {
                    best = cur;
                }
                if (best.CrcMatched >= 2 && (best.TextureCrcChecked == 0 || (best.TextureCrcMatched >= 1 && best.TextureCrcMatched * 2 >= best.TextureCrcChecked)))
                    break;   // definitive proof found
            }
            return best;
        }
    }
}
