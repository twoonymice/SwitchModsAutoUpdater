// v2.2.18 (Eric): gate big GameBanana downloads (7z / solid RAR, Step 3, tie-break) on value.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class BigDownloadGateV2218
    {
        [ThreadStatic] public static List<RankedCandidateV2200> Ranked;
        [ThreadStatic] public static RankedCandidateV2200 Candidate;
        [ThreadStatic] public static bool VerifiedThisScan;
        [ThreadStatic] static HashSet<RankedCandidateV2200> allowedV2218;
        static HashSet<RankedCandidateV2200> AllowedCandidates
        {
            get { if (allowedV2218 == null) allowedV2218 = new HashSet<RankedCandidateV2200>(); return allowedV2218; }
        }

        public static void Begin(List<RankedCandidateV2200> ranked) { Ranked = ranked; Candidate = null; allowedV2218 = new HashSet<RankedCandidateV2200>(); }   // keeps VerifiedThisScan from the cheap pass
        public static void StartScan() { VerifiedThisScan = false; allowedV2218 = new HashSet<RankedCandidateV2200>(); Ranked = null; Candidate = null; }
        public static void End() { Ranked = null; Candidate = null; }

        static bool TypeMismatch(RankedCandidateV2200 c)
        {
            string h = c == null ? "" : c.HintText ?? "";
            return h.Contains("type: skin ✗") || h.Contains("fighter:") && h.Contains("✗") && h.Contains("fighter") && System.Text.RegularExpressions.Regex.IsMatch(h, "fighter:[^·]*✗")
                || System.Text.RegularExpressions.Regex.IsMatch(h, "type:[^·]*✗");
        }

        static bool WeakEvidence(RankedCandidateV2200 c)
        {
            string h = c == null ? "" : c.HintText ?? "";
            if (SkinCrcVerifyV2217.HasStrongContentProof(c)) return false;
            return h.IndexOf("path only", StringComparison.OrdinalIgnoreCase) >= 0
                || h.IndexOf("weak", StringComparison.OrdinalIgnoreCase) >= 0
                || h.IndexOf("sizes not confirmed", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // archiveSize <= 0 when unknown.
        public static bool Allow(string kind, RankedCandidateV2200 c, long archiveSize)
        {
            var ranked = Ranked;
            if (c == null) c = Candidate;
            if (ranked == null || ranked.Count == 0 || c == null)
            {
                // No ranking context (shouldn't happen in a live scan): keep the old behaviour but still honour the cap.
                return FitsCap(archiveSize);
            }
            if (VerifiedThisScan) { Skip(kind); return false; }

            // Verification ladder: expensive downloads only for the top 3 plausible candidates by value.
            var ladder = ranked.Where(x => x != null && !TypeMismatch(x))
                .OrderByDescending(x => SkinCrcVerifyV2217.HasStrongNameEvidence(x) ? 1 : 0)
                .ThenByDescending(x => x.Confidence)
                .ThenByDescending(x => x.Order)
                .Take(3).ToList();
            if (!ladder.Contains(c)) { Skip(kind); return false; }
            if (AllowedCandidates.Count >= 3 && !AllowedCandidates.Contains(c)) { Skip(kind); return false; }
            AllowedCandidates.Add(c);

            var ordered = ranked.OrderByDescending(x => x.Confidence).ToList();
            var top = ordered[0];
            int idx = ordered.IndexOf(c);

            // (a) plausible
            bool plausible = !TypeMismatch(c) && (c.Confidence >= 50 || idx < 2);
            if (!plausible) { Skip(kind); return false; }

            // (b) result could still change
            bool topSettled = top.Confidence >= 100 && SkinCrcVerifyV2217.HasStrongContentProof(top);
            bool close = ordered.Count < 2 || top.Confidence - ordered[1].Confidence <= 15;
            bool topWeak = WeakEvidence(top);
            if (topSettled || !(close || topWeak)) { Skip(kind); return false; }

            // (c) cap and remaining ceiling
            if (!FitsCap(archiveSize))
            {
                // v2.2.18: a worthwhile check over the cap or budget is offered to the user instead of being skipped silently.
                if (archiveSize > 0 && ExtraCheckConsentV2218.PreApproved(archiveSize))
                {
                    ExtraCheckConsentV2218.LiftBudgetForAllowedDownload();
                    AutoLimitsV2218.CountBigDownload(kind + "_done");
                    return true;
                }
                ExtraCheckConsentV2218.Note(kind, archiveSize);
                Skip(kind);
                return false;
            }
            AutoLimitsV2218.CountBigDownload(kind + "_done");
            return true;
        }

        static bool FitsCap(long archiveSize)
        {
            if (DeepFileMatchV2211.BudgetExpired) return false;
            long cap = AutoLimitsV2218.DownloadCapBytes();
            if (archiveSize > 0 && archiveSize > cap) return false;
            if (archiveSize > 0 && AutoLimitsV2218.SpeedKnown("net"))
            {
                double secs = archiveSize / AutoLimitsV2218.SpeedBps("net");
                if (secs > AutoLimitsV2218.RemainingSeconds()) return false;
            }
            return true;
        }

        static void Skip(string kind) { AutoLimitsV2218.CountBigDownload(kind + "_skipped"); }

        public static void NoteVerified() { VerifiedThisScan = true; }
    }
}
