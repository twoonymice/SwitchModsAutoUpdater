using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.9: break Deep Scan ties between path-only skin matches (mostly .rar uploads, whose GameBanana file lists have no sizes).
    // 1. exact path-set match (same files, no extras, same slot), then the installed/archive ratio and slot match
    // 2. RAR4/RAR5 header reads over HTTP Range (names + unpacked sizes), cached in the shared skin index
    // 3. last resort: download at most 3 tied candidates (each up to 100 MB) to temp files, read sizes, delete the temp files
    public static class SkinTieBreakV229
    {
        public const long MaxDownloadBytes = 100L * 1024 * 1024;
        public const int MaxDownloads = 3;
        public static Action<int, int, string> Progress;
        public static int RarReadsForTest, DownloadsForTest;
        public static bool DisableDownloadsForTest;
        public static string LastMethod = "";

        public class SetInfo
        {
            public bool Exact;
            public bool SameSlot;
            public int Missing;
            public double Ratio;
        }

        static HashSet<string> Slots(IEnumerable<string> paths)
        {
            var s = new HashSet<string>();
            foreach (var p in paths)
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(p, @"(^|/)(c\d\d)(?=/|$)"))
                    s.Add(m.Groups[2].Value);
            return s;
        }

        public static SetInfo PathSet(List<KeyValuePair<string, long>> local, string modId)
        {
            var arcs = SkinFileMatchV226.CheapListsV228(modId);
            if (arcs == null || local == null || local.Count == 0) return null;
            var L = new HashSet<string>(local.Select(kv => kv.Key));
            var Ls = Slots(L);
            SetInfo best = null;
            foreach (var a in arcs)
            {
                var A = new HashSet<string>(a);
                if (A.Count == 0) continue;
                int missing = L.Count(x => !A.Contains(x));
                int extra = A.Count(x => !L.Contains(x));
                var As = Slots(A);
                bool sameSlot = Ls.Count > 0 && Ls.All(x => As.Contains(x)) && A.Any(x => L.Contains(x));
                var info = new SetInfo { Exact = missing == 0 && extra == 0, SameSlot = sameSlot, Missing = missing, Ratio = (double)(L.Count - missing) / A.Count };
                if (best == null || (info.Exact && !best.Exact) || (info.Exact == best.Exact && info.Missing < best.Missing)
                    || (info.Exact == best.Exact && info.Missing == best.Missing && info.Ratio > best.Ratio))
                    best = info;
            }
            return best;
        }

        static void Hint(RankedCandidateV2200 c, string h)
        {
            if (!c.Hints.Contains(h)) c.Hints.Add(h);
            c.Gb.HintsV2200 = c.HintText;
        }

        static void Demote(RankedCandidateV2200 c, string why)
        {
            if (c.Confidence >= 99 && !c.HintText.Contains("GameBanana ID")) c.Confidence = 98;
            c.Order -= 1.0;
            Hint(c, why);
            c.Gb.Score = c.Confidence / 100.0;
        }

        static List<RankedCandidateV2200> TiedTop(List<RankedCandidateV2200> ranked)
        {
            if (ranked.Count == 0) return new List<RankedCandidateV2200>();
            int top = ranked[0].Confidence;
            return ranked.Where(c => c.Confidence == top).ToList();
        }

        static bool IsPathOnlyTie(List<RankedCandidateV2200> tied)
        {
            return tied.Count >= 2 && tied[0].Confidence == 99 && tied.Any(c => c.HintText.Contains("path only"));
        }

        public static string BreakTies(List<KeyValuePair<string, long>> local, List<RankedCandidateV2200> ranked, CancellationToken ct)
        {
            LastMethod = "";
            BigDownloadGateV2218.Begin(ranked);   // v2.2.18
            ranked.Sort((a, b) => b.Order.CompareTo(a.Order));
            var tied = TiedTop(ranked);
            if (!IsPathOnlyTie(tied)) return "";

            // ---- 1. exact path-set match ----
            string m1 = "";
            var info = new Dictionary<string, SetInfo>();
            foreach (var c in tied) { var s = PathSet(local, c.Gb.ModId); if (s != null) info[c.Gb.ModId] = s; }
            var exact = tied.Where(c => info.ContainsKey(c.Gb.ModId) && info[c.Gb.ModId].Exact && info[c.Gb.ModId].SameSlot).ToList();
            if (exact.Count >= 1 && exact.Count < tied.Count)
            {
                foreach (var c in tied.Where(c => !exact.Contains(c))) Demote(c, "not the exact file set of the installed mod ✗");
                foreach (var c in exact) { Hint(c, "exact file set: same files, no extras, same slot ✓"); c.Order += 0.5; }
                m1 = "exact path-set match";
            }
            else if (exact.Count == 0)
            {
                var pool = tied.Where(c => info.ContainsKey(c.Gb.ModId)).ToList();
                if (pool.Count >= 2)
                {
                    Func<RankedCandidateV2200, double> key = c => { var s = info[c.Gb.ModId]; return (s.SameSlot ? 10 : 0) - s.Missing + s.Ratio; };
                    double bestKey = pool.Max(key);
                    var best = pool.Where(c => Math.Abs(key(c) - bestKey) < 0.0001).ToList();
                    if (best.Count < tied.Count && best.Count >= 1)
                    {
                        foreach (var c in tied.Where(c => !best.Contains(c))) Demote(c, "fewer installed files or more extra files than the best match ✗");
                        foreach (var c in best) { var s = info[c.Gb.ModId]; Hint(c, "closest file set (" + Math.Round(s.Ratio * 100) + "% of the archive files are installed" + (s.SameSlot ? ", same slot" : "") + ") ✓"); c.Order += 0.5; }
                        m1 = "path-set ratio / slot match";
                    }
                }
            }

            ranked.Sort((a, b) => b.Order.CompareTo(a.Order));
            tied = TiedTop(ranked);
            if (!IsPathOnlyTie(tied)) { LastMethod = m1; return m1; }

            // ---- 2. RAR header reads ----
            bool anyRar = false;
            foreach (var c in tied)
            {
                ct.ThrowIfCancellationRequested();
                if (ReadRarSizes(c.Gb.ModId)) anyRar = true;
            }
            if (anyRar)
            {
                foreach (var c in tied)
                {
                    var fr = SkinFileMatchV226.Compare(local, c.Gb.ModId);
                    if (fr == null) continue;
                    ApplySized(c, fr);
                }
                ranked.Sort((a, b) => b.Order.CompareTo(a.Order));
                tied = TiedTop(ranked);
                if (tied.Count < 2) { LastMethod = "RAR header sizes"; return LastMethod; }
            }

            // ---- 3. last resort download while a tie remains ----
            if (DisableDownloadsForTest || SkinFileMatchV226.ListsHookForTest != null) return "";
            int done = 0;
            var targets = tied.OrderByDescending(x => SkinCrcVerifyV2217.HasStrongNameEvidence(x) ? 1 : 0).ThenByDescending(x => x.Order).Take(MaxDownloads).ToList();   // v2.2.18 strongest value first
            foreach (var c in targets)
            {
                ct.ThrowIfCancellationRequested();
                done++;
                if (Progress != null) try { Progress(done, targets.Count, "Tie at the top: downloading " + c.Gb.Name + " to confirm file sizes…"); } catch { }
                BigDownloadGateV2218.Candidate = c;   // v2.2.18
                if (DeepFileMatchV2211.BudgetExpired && !ExtraCheckConsentV2218.AllowExtraNow) break;
                if (!BigDownloadGateV2218.Allow("tie", c, 0)) continue;
                if (DownloadSizes(c.Gb.ModId, ct))
                {
                    var fr = SkinFileMatchV226.Compare(local, c.Gb.ModId);
                    if (fr != null) ApplySized(c, fr);
                }
                ranked.Sort((a, b) => b.Order.CompareTo(a.Order));
                if (!IsPathOnlyTie(TiedTop(ranked))) break;   // v2.2.18: stop once one download settles the tie
            }
            ranked.Sort((a, b) => b.Order.CompareTo(a.Order));
            tied = TiedTop(ranked);
            if (tied.Count < 2) LastMethod = "archive download";
            return LastMethod;
        }

        static void ApplySized(RankedCandidateV2200 c, SkinFileMatchV226.Result fr)
        {
            if (!fr.SizesKnown) return;
            if (SkinCrcVerifyV2217.HasStrongContentProof(c)) return;
            bool moved = fr.Matched < fr.SlotlessMatched && fr.Frac < 0.9;
            bool hasName = SkinCrcVerifyV2217.HasStrongNameEvidence(c);
            c.Hints.RemoveAll(x => x.Contains("files match archive"));
            if (fr.SlotlessFrac >= 0.9 && fr.SlotlessMatched >= 3 && fr.Frac >= 0.9 && !moved)
            {
                if (hasName)
                {
                    c.Confidence = 100;
                    c.Hints.Insert(0, fr.SlotlessMatched + "/" + fr.Local + " files match archive (path + size) ✓");
                    c.Order = 100 + c.Confidence + fr.SlotlessFrac * 5 + fr.Frac * 3 + Math.Min(fr.SlotlessMatched, 200) / 1000.0;
                }
                else
                {
                    c.Confidence = Math.Min(84, Math.Max(c.Confidence, 78));
                    c.Hints.Insert(0, fr.SlotlessMatched + "/" + fr.Local + " files match archive (paths+sizes, weak)");
                    c.Order = c.Confidence + fr.SlotlessFrac * 2 + fr.Frac * 0.5 + Math.Min(fr.SlotlessMatched, 200) / 1000.0;
                }
            }
            else if (fr.SlotlessFrac >= 0.9 && fr.Frac < 0.9 && !moved)
            {
                c.Confidence = Math.Min(c.Confidence, hasName ? 90 : 75);
                c.Hints.Insert(0, fr.Matched + "/" + fr.Local + " files match archive (path + size), sizes differ ✗");
                c.Order = Math.Min(c.Order, c.Confidence + fr.SlotlessFrac * 2);
            }
            else
            {
                c.Confidence = Math.Min(c.Confidence, hasName ? 92 : 84);
                c.Hints.Insert(0, fr.SlotlessMatched + "/" + fr.Local + " files match archive (paths+sizes, weak)");
                c.Order = c.Confidence + fr.SlotlessFrac * 2;
            }
            c.Gb.Score = c.Confidence / 100.0;
            c.Gb.Confidence = c.Confidence >= 85 ? "high" : c.Confidence >= 60 ? "medium" : "low";
            c.Gb.HintsV2200 = c.HintText;
        }

        // Read RAR headers for the candidate's .rar uploads and cache sizes in the shared index. True when sizes are known.
        public static bool ReadRarSizes(string modId)
        {
            var me = SkinIndexV228.EnsureRaw(modId);
            if (me == null) return false;
            bool known = false, changed = false;
            foreach (var u in me.Uploads)
            {
                string ext = Path.GetExtension(u.Name ?? "").ToLowerInvariant();
                if (ext != ".rar") { if (u.Sized != null) known = true; continue; }
                if (u.Sized != null) { known = true; continue; }
                if (u.Url.Length == 0 || u.Size <= 0 || u.Size > SkinFileMatchV226.MaxArchiveBytes) continue;
                RarReadsForTest++;
                var list = RarHeadersV229.List(u.Url, u.Size);
                if (list != null && list.Count > 0)
                {
                    u.Sized = list.Select(kv => new KeyValuePair<string, long>(SkinFileMatchV226.Normalize(kv.Key) ?? "", kv.Value)).Where(kv => kv.Key.Length > 0).ToList();
                    u.SizedTried = true;
                    changed = true;
                    if (u.Sized.Count > 0) known = true;
                }
            }
            if (changed) SkinIndexV228.SaveMod(me);
            return known;
        }

        static bool DownloadSizes(string modId, CancellationToken ct)
        {
            var me = SkinIndexV228.EnsureRaw(modId);
            if (me == null) return false;
            bool known = false, changed = false;
            foreach (var u in me.Uploads)
            {
                if (u.Sized != null) { known = true; continue; }
                long tieCapV2218 = AutoLimitsV2218.DownloadCapBytes();   // v2.2.18 dynamic cap
                if (u.Url.Length == 0 || u.Size <= 0 || u.Size > tieCapV2218) continue;
                string ext = Path.GetExtension(u.Name ?? "").ToLowerInvariant();
                string tmp = Path.Combine(Path.GetTempPath(), "sua_tie229_" + Guid.NewGuid().ToString("N") + ext);
                try
                {
                    DownloadsForTest++;
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var req = (HttpWebRequest)WebRequest.Create(u.Url);
                    req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                    req.AllowAutoRedirect = true; DeepFileMatchV2211.ClampScanTimeoutV2218(req, 30000, 60000);
                    using (DeepFileMatchV2211.AbortAtBudgetV2223(req))
                    using (var resp = req.GetResponse())
                    using (var st = new DeepFileMatchV2211.DlBudgetStream(resp.GetResponseStream()))
                    using (var fo = File.Create(tmp))
                    {
                        var buf = new byte[81920]; int n; long got = 0;
                        while ((n = st.Read(buf, 0, buf.Length)) > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            got += n;
                            if (got > tieCapV2218 || DeepFileMatchV2211.BudgetExpired) throw new IOException("too large");
                            fo.Write(buf, 0, n);
                        }
                    }
                    List<KeyValuePair<string, long>> list = null;
                    if (ext == ".zip")
                    {
                        list = new List<KeyValuePair<string, long>>();
                        using (var z = System.IO.Compression.ZipFile.OpenRead(tmp))
                            foreach (var e in z.Entries)
                                if (!string.IsNullOrEmpty(e.Name)) list.Add(new KeyValuePair<string, long>(e.FullName, e.Length));
                    }
                    else list = EmbeddedSharpCompressV1771.ListEntriesV226(tmp);
                    if (list != null && list.Count > 0)
                    {
                        u.Sized = list.Select(kv => new KeyValuePair<string, long>(SkinFileMatchV226.Normalize(kv.Key) ?? "", kv.Value)).Where(kv => kv.Key.Length > 0).ToList();
                        u.SizedTried = true;
                        changed = true;
                        if (u.Sized.Count > 0) known = true;
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch { }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            }
            if (changed) SkinIndexV228.SaveMod(me);
            return known;
        }
    }
}
