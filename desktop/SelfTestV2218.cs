using System;
using System.Collections.Generic;

namespace SwitchAutoUpdater
{
    // v2.2.18: lean tests for auto file-size defaults, download caps, the big-download value gate and "No reliable match found".
    public static class SelfTestV2218
    {
        static RankedCandidateV2200 C(string id, int conf, string hints)
        {
            var c = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = id, Name = "mod " + id }, Confidence = conf, Order = conf };
            foreach (var h in hints.Split('|')) if (h.Length > 0) c.Hints.Add(h);
            return c;
        }

        public static void Run(Action<string, bool, string> check)
        {
            AutoLimitsV2218.NoPersistForTest = true;
            AutoLimitsV2218.ClearForTest();
            try
            {
                // Speed unknown: fixed defaults and 25 MB download cap.
                int sd0 = AutoLimitsV2218.ComputeAutoMb("sd", 100, 4, 512, 2);
                int wifi0 = AutoLimitsV2218.ComputeAutoMb("wifi", 4, 1, 100, 4);
                long cap0 = AutoLimitsV2218.DownloadCapBytes();
                check("220. v2.2.18: until speed is measured, auto limits stay at 100 MB / 4 MB and downloads at 25 MB",
                    sd0 == 100 && wifi0 == 4 && cap0 == 25L * 1024 * 1024, "");

                // Speed in, default out. Wi-Fi at 1 MB/s: 48 s / 4 files = 12 MB.
                for (int i = 0; i < 3; i++) AutoLimitsV2218.RecordSample("wifi", 4L * 1024 * 1024, 4.0);
                int wifi = AutoLimitsV2218.ComputeAutoMb("wifi", 4, 1, 100, 4);
                for (int i = 0; i < 3; i++) AutoLimitsV2218.RecordSample("sd", 200L * 1024 * 1024, 1.0);
                int sd = AutoLimitsV2218.ComputeAutoMb("sd", 100, 4, 512, 2);
                for (int i = 0; i < 3; i++) AutoLimitsV2218.RecordSample("net", 50L * 1024 * 1024, 1.0);
                long cap = AutoLimitsV2218.DownloadCapBytes();
                check("221. v2.2.18: measured speed sets the auto default (Wi-Fi 1 MB/s -> 12 MB, fast SD -> 512 MB) and the download cap stays within 10-250 MB",
                    wifi == 12 && sd == 512 && cap >= 10L * 1024 * 1024 && cap <= 250L * 1024 * 1024 && cap != 25L * 1024 * 1024, "");

                // User-set slider is respected.
                AutoLimitsV2218.WifiUserSet = true;
                int kept = AutoLimitsV2218.EffectiveWifiMb(3);
                AutoLimitsV2218.WifiUserSet = false;
                int auto = AutoLimitsV2218.EffectiveWifiMb(3);
                check("222. v2.2.18: a manually moved slider keeps the user's value; otherwise the auto default applies",
                    kept == 3 && auto == 12, "");
            }
            finally { AutoLimitsV2218.ClearForTest(); AutoLimitsV2218.NoPersistForTest = false; }

            // Big download gate.
            AutoLimitsV2218.NoPersistForTest = true;
            AutoLimitsV2218.ClearForTest();
            var settled = new List<RankedCandidateV2200> { C("1", 100, "checksums ✓"), C("2", 60, "path only") };
            BigDownloadGateV2218.Begin(settled);
            bool a1 = BigDownloadGateV2218.Allow("step3", settled[1], 5L * 1024 * 1024);
            var close = new List<RankedCandidateV2200> { C("3", 80, "path only, weak"), C("4", 72, "type: skin ✓") };
            BigDownloadGateV2218.Begin(close);
            bool a2 = BigDownloadGateV2218.Allow("tie", close[1], 5L * 1024 * 1024);
            var far = new List<RankedCandidateV2200> { C("5", 95, "title ✓ · path + size"), C("6", 40, "type: skin ✓") };
            BigDownloadGateV2218.Begin(far);
            bool a3 = BigDownloadGateV2218.Allow("tie", far[1], 5L * 1024 * 1024);
            bool a4 = BigDownloadGateV2218.Allow("7z_solid_rar", close[0], 400L * 1024 * 1024);
            BigDownloadGateV2218.End();
            AutoLimitsV2218.NoPersistForTest = false;
            check("223. v2.2.18: big downloads are skipped when the top is CRC-verified, when a candidate is implausible, or over the cap; allowed when the top two are close",
                !a1 && a2 && !a3 && !a4, "");

            // No reliable match.
            var weak = new BulkCandV2200 { MatchType = "Deep Scan", Confidence = 49, Hints = "13/15 files match archive (path only, sizes not confirmed) · type: skin ✓", Save = new BulkLinkCandidateV1420 { LinkTarget = "1" } };
            var named = new BulkCandV2200 { MatchType = "Deep Scan", Confidence = 49, Hints = "type: ui ✓ · title ✓", Save = new BulkLinkCandidateV1420 { LinkTarget = "2" } };
            var it = new BulkLinkItemV2125();
            var list = new List<BulkCandV2200> { weak };
            BulkLinkEngineV2125.ChooseTopV2218(it, list);
            bool none = !it.HasMatch && it.Note == BulkLinkEngineV2125.NoReliableMatchNoteV2218 && it.Candidates.Count == 0 || !it.HasMatch;
            var it2 = new BulkLinkItemV2125();
            BulkLinkEngineV2125.ChooseTopV2218(it2, new List<BulkCandV2200> { named });
            check("224. v2.2.18: weak path-only low-confidence Deep Scan shows No reliable match found; a title-matched low score stays shown",
                !it.HasMatch && it.Note.StartsWith("No reliable match found") && it2.HasMatch, "");

            AutoLimitsV2218.NoPersistForTest = true;
            AutoLimitsV2218.ClearForTest();
            var lad = new List<RankedCandidateV2200> { C("a", 70, "title ✓"), C("b", 66, "path only, weak"), C("c", 62, "path only, weak"), C("d", 58, "path only, weak") };
            BigDownloadGateV2218.Begin(lad);
            bool l1 = BigDownloadGateV2218.Allow("step3", lad[0], 1024);
            bool l2 = BigDownloadGateV2218.Allow("step3", lad[1], 1024);
            bool l3 = BigDownloadGateV2218.Allow("step3", lad[2], 1024);
            bool l4 = BigDownloadGateV2218.Allow("step3", lad[3], 1024);
            BigDownloadGateV2218.StartScan();   // fresh scan, cheap pass verified nothing
            BigDownloadGateV2218.Begin(lad);
            bool l5 = BigDownloadGateV2218.Allow("tie", lad[0], 1024);
            BigDownloadGateV2218.NoteVerified();   // that download verified the candidate
            bool l6 = BigDownloadGateV2218.Allow("tie", lad[1], 1024);
            BigDownloadGateV2218.StartScan();
            BigDownloadGateV2218.NoteVerified();   // cheap checksum pass verified a candidate
            BigDownloadGateV2218.Begin(lad);     // tie-break starts later in the same scan
            bool l7 = BigDownloadGateV2218.Allow("tie", lad[0], 1024);
            BigDownloadGateV2218.End();
            AutoLimitsV2218.NoPersistForTest = false;
            check("226. v2.2.18: when the cheap checksum pass already verified a match, the expensive download ladder does not run",
                !l7, "");
            check("225. v2.2.18: expensive downloads go through the top 3 plausible candidates by value and stop once one is CRC-verified",
                l1 && l2 && l3 && !l4 && l5 && !l6, "");
        }
    }
}
