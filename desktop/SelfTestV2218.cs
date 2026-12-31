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

            // E.M.M.I. Ridley effects: add-on folder links to the main mod page #297268.
            bool names = AddonPartV2218.PartOf("E.M.M.I. Ridley effects") == "effects"
                && AddonPartV2218.RelatedNames("E.M.M.I. Ridley effects", "E.M.M.I. Ridley")
                && !AddonPartV2218.RelatedNames("Fire Mario", "Dark Bowser");
            AddonPartV2218.PageHookForTest = (id, folder) => id == "297268";
            AddonPartV2218.MappingsHookForTest = () => new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("E.M.M.I. Ridley", "297268") };
            var wrong = C("399742", 100, "1/1 files match (CRC32 verified) ✓");
            var main = C("297268", 80, "title ✓");
            var hEff = new ScanHintsV2200 { Folder = "E.M.M.I. Ridley effects", Display = "E.M.M.I. Ridley effects", Kind = "effect" };
            List<RankedCandidateV2200> linked = null;
            try { linked = AddonPartV2218.ApplyToScan(hEff, new List<RankedCandidateV2200> { wrong, main }); }
            finally { AddonPartV2218.PageHookForTest = null; AddonPartV2218.MappingsHookForTest = null; }
            check("227. v2.2.18: an add-on folder (E.M.M.I. Ridley effects) links to the main mod page #297268 that carries the effects upload",
                names && linked != null && linked[0].Gb.ModId == "297268" && linked[0].HintText.Contains("add-on part"), "");

            var partRow = new ComponentRow { Component = "E.M.M.I. Ridley effects", ModFolder = "E.M.M.I. Ridley effects", IsCosmeticMod = true };
            var mainRow = new ComponentRow { Component = "E.M.M.I. Ridley", ModFolder = "E.M.M.I. Ridley", IsCosmeticMod = true };
            var partIt = new BulkLinkItemV2125 { Row = partRow, ModName = "E.M.M.I. Ridley effects", IsGameBanana = true };
            var mainIt = new BulkLinkItemV2125 { Row = mainRow, ModName = "E.M.M.I. Ridley", IsGameBanana = true };
            var gbMain = new GbSearchCandidate { ModId = "297268", Name = "E.M.M.I. Ridley" };
            BulkLinkEngineV2125.Choose(partIt, BulkLinkEngineV2125.FromGb(partRow, gbMain, 97, "Deep Scan", ""));
            BulkLinkEngineV2125.Choose(mainIt, BulkLinkEngineV2125.FromGb(mainRow, gbMain, 100, "Deep Scan", ""));
            var conflicts = SourceConflictsV2210.PanelConflicts(new List<BulkLinkItemV2125> { partIt, mainIt });
            bool grouped = conflicts.Count == 0 && SourceConflictsV2210.PartsV2218.ContainsKey(partIt);
            var other = new GbSearchCandidate { ModId = "399742", Name = "Red Ridley Effects" };
            BulkLinkEngineV2125.Choose(partIt, BulkLinkEngineV2125.FromGb(partRow, other, 90, "Deep Scan", ""));
            bool different = SourceConflictsV2210.KeyOf(partIt) != SourceConflictsV2210.KeyOf(mainIt) && AddonPartV2218.RelatedNames(partIt.ModName, mainIt.ModName);
            check("228. v2.2.18: related parts sharing a source are grouped as parts of the same mod, and different sources are detected as related",
                grouped && different, "grouped=" + grouped + " different=" + different);

            // File-based related folders, with deliberately unrelated folder names.
            string testErr = "";
            bool fileRelated = false, injected = false, crcMismatch = false;
            try
            {
                RelatedFilesV2218.ForgetForTest();
                var mainUp = RelatedFilesV2218.FromList("emmi_ridley.rar", new[] {
                    "E.M.M.I. Ridley/fighter/ridley/model/body/c07/model.numdlb",
                    "E.M.M.I. Ridley/fighter/ridley/model/body/c07/def.nutexb",
                    "E.M.M.I. Ridley/ui/replace/chara/chara_1/chara_1_ridley_07.bntx" });
                mainUp.Url = "https://gamebanana.com/dl/596142";
                var fxUp = RelatedFilesV2218.FromList("emmi_ridley_effects.rar", new[] { "E.M.M.I. Ridley Effects/effect/fighter/ridley/ef_ridley.eff" });
                fxUp.Url = "https://gamebanana.com/dl/596143";
                var page = new List<RelatedFilesV2218.Upload> { mainUp, fxUp };
                Func<string[], List<KeyValuePair<string, long>>> F = paths => System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(paths, x => new KeyValuePair<string, long>(x, -1)));
                var localFiles = new Dictionary<string, List<KeyValuePair<string, long>>>(StringComparer.OrdinalIgnoreCase);
                localFiles["Alien suit"] = F(new[] { "fighter/ridley/model/body/c07/model.numdlb", "fighter/ridley/model/body/c07/def.nutexb" });
                localFiles["Blue sparkles"] = F(new[] { "effect/fighter/ridley/ef_ridley.eff" });
                localFiles["Texture only"] = F(new[] { "fighter/ridley/model/body/c07/def.nutexb" });
                localFiles["Something else"] = F(new[] { "fighter/mario/model/body/c00/model.numdlb" });
                RelatedFilesV2218.PageHookForTest = id => id == "297268" ? page : new List<RelatedFilesV2218.Upload>();
                RelatedFilesV2218.LocalHookForTest = (folder, dir) => { List<KeyValuePair<string, long>> v; return localFiles.TryGetValue(folder, out v) ? v : new List<KeyValuePair<string, long>>(); };
                AddonPartV2218.MappingsHookForTest = () => new List<KeyValuePair<string, string>>();
                Func<string, string, BulkLinkItemV2125> item = (name, id) =>
                {
                    var row = new ComponentRow { Component = name, ModFolder = name, IsCosmeticMod = true };
                    var x = new BulkLinkItemV2125 { Row = row, ModName = name, IsGameBanana = true };
                    BulkLinkEngineV2125.Choose(x, BulkLinkEngineV2125.FromGb(row, new GbSearchCandidate { ModId = id, Name = "mod " + id }, 90, BulkLinkEngineV2125.Deep, ""));
                    return x;
                };
                var mi = item("Alien suit", "297268");
                var fi = item("Blue sparkles", "399742");
                var si = item("Texture only", "399742");
                var ni = item("Something else", "111");
                bool warned = RelatedFilesV2218.FindMain(fi, new[] { fi, mi }) == mi
                    && RelatedFilesV2218.FindMain(si, new[] { si, mi }) == mi
                    && RelatedFilesV2218.FindMain(ni, new[] { ni, mi }) == null
                    && RelatedFilesV2218.FindMain(mi, new[] { fi, mi }) == null;
                BulkLinkEngineV2125.Choose(fi, BulkLinkEngineV2125.FromGb(fi.Row, new GbSearchCandidate { ModId = "297268", Name = "E.M.M.I. Ridley" }, 97, BulkLinkEngineV2125.Deep, ""));
                bool group = SourceConflictsV2210.PanelConflicts(new[] { fi, mi }).Count == 0 && SourceConflictsV2210.PartsV2218.ContainsKey(fi);
                BulkLinkEngineV2125.Choose(fi, BulkLinkEngineV2125.FromGb(fi.Row, other, 90, BulkLinkEngineV2125.Deep, ""));
                AddonPartV2218.MappingsHookForTest = () => new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("Alien suit", "297268") };
                var outside = RelatedFilesV2218.FindMain(fi, new[] { fi });
                fileRelated = warned && group && outside != null && outside.ModName == "Alien suit" && SourceConflictsV2210.KeyOf(outside) == "gb:297268";
                if (!fileRelated) testErr = "warned=" + warned + " group=" + group + " outside=" + (outside != null);

                // The main mod is linked, but the search returned only the wrong page (or nothing).
                localFiles["E.M.M.I. Ridley"] = localFiles["Alien suit"];
                localFiles["E.M.M.I. Ridley effects"] = localFiles["Blue sparkles"];
                AddonPartV2218.MappingsHookForTest = () => new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("E.M.M.I. Ridley", "297268") };
                string readUrl = "";
                RelatedFilesV2218.HeaderHookForTest = u =>
                {
                    readUrl = u.Url;
                    var h = RelatedFilesV2218.FromList(u.Name, new string[0]);
                    h.Url = u.Url;
                    RelatedFilesV2218.Add(h, "E.M.M.I. Ridley Effects/effect/fighter/ridley/ef_ridley.eff", -1, true, 1234u);
                    return h;
                };
                RelatedFilesV2218.LocalCrcHookForTest = path => 1234u;
                var res1 = AddonPartV2218.ApplyToScan(hEff, new List<RankedCandidateV2200> { C("399742", 90, "title ✓") });
                var res2 = AddonPartV2218.ApplyToScan(hEff, new List<RankedCandidateV2200>());
                injected = res1.Count == 2 && res1[0].Gb.ModId == "297268" && res1[0].Confidence == 100
                    && res1[0].HintText.Contains("emmi_ridley_effects.rar") && readUrl == fxUp.Url
                    && res2.Count == 1 && res2[0].Gb.ModId == "297268";
                RelatedFilesV2218.LocalCrcHookForTest = path => 9999u;
                var res3 = AddonPartV2218.ApplyToScan(hEff, new List<RankedCandidateV2200> { C("399742", 90, "title ✓") });
                crcMismatch = res3[0].Gb.ModId == "399742" && System.Linq.Enumerable.Any(res3, c => c.Gb.ModId == "297268" && c.Confidence < 60);
            }
            catch (Exception ex) { testErr += ex.Message; }
            finally
            {
                RelatedFilesV2218.PageHookForTest = null;
                RelatedFilesV2218.LocalHookForTest = null;
                RelatedFilesV2218.HeaderHookForTest = null;
                RelatedFilesV2218.LocalCrcHookForTest = null;
                AddonPartV2218.MappingsHookForTest = null;
                RelatedFilesV2218.ForgetForTest();
            }
            check("230. v2.2.18: differently named folders are related when cached archive files show a subset or complement, including an already linked main mod",
                fileRelated, testErr);
            check("231. v2.2.18: Deep Scan adds the missing main mod page and verifies it against emmi_ridley_effects.rar; a checksum mismatch is not promoted",
                injected && crcMismatch, testErr + " injected=" + injected + " mismatch=" + crcMismatch);

            bool thumb = false, gallery = false;
            try
            {
                var drow = new ComponentRow { Component = "E.M.M.I. Ridley", ModFolder = "E.M.M.I. Ridley", IsCosmeticMod = true, SwitchPath = "ultimate/mods/E.M.M.I. Ridley", GameBananaId = "297268", GameBananaUrl = "https://gamebanana.com/mods/297268" };
                var dlg = new SmashModDetailsDialogV170(null, "", drow, () => "");
                thumb = dlg.GbThumbTopForTestV2218 != null && dlg.GbThumbTopForTestV2218.MaxHeight <= 160 && dlg.GbThumbTopImageForTestV2218.Stretch == System.Windows.Media.Stretch.Uniform;
                dlg.Close();
            }
            catch { }

            string galleryErr = "";
            string testPage = "https://gamebanana.com/mods/297268";
            var images = new List<string> { "https://images.gamebanana.com/img/ss/mods/test2218_one.png", "https://images.gamebanana.com/img/ss/mods/test2218_two.png" };
            var previousDetails = EssentialsDetailsFetcherV171.SwapForTestV2218(testPage, new EssentialsLiveDetailsV171 { Ok = true, ImageUrls = images });
            var previousDownload = ImageLightbox.DownloadHook;
            bool previousNonModal = ImageLightbox.NonModalForTest;
            SmashModDetailsDialogV170 details = null;
            ImageLightboxDialog viewer = null;
            try
            {
                ImageLightbox.DownloadHook = url => null;
                ImageLightbox.NonModalForTest = true;
                var drow = new ComponentRow { Component = "E.M.M.I. Ridley", ModFolder = "E.M.M.I. Ridley", IsCosmeticMod = true, SwitchPath = "ultimate/mods/E.M.M.I. Ridley", GameBananaId = "297268", GameBananaUrl = testPage };
                details = new SmashModDetailsDialogV170(null, "", drow, () => "");
                ImageLightbox.LastOpened = null;
                var click = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left);
                click.RoutedEvent = System.Windows.UIElement.MouseLeftButtonUpEvent;
                details.GbThumbTopForTestV2218.RaiseEvent(click);
                viewer = ImageLightbox.LastOpened;
                gallery = viewer != null && viewer.IsVisible && System.Linq.Enumerable.SequenceEqual(viewer.GalleryUrlsForTestV2218, images);
            }
            catch (Exception ex) { galleryErr = ex.GetType().Name + ": " + ex.Message; }
            finally
            {
                try { if (viewer != null) viewer.Close(); } catch { }
                try { if (details != null) details.Close(); } catch { }
                ImageLightbox.DownloadHook = previousDownload;
                ImageLightbox.NonModalForTest = previousNonModal;
                EssentialsDetailsFetcherV171.SwapForTestV2218(testPage, previousDetails);
            }
            check("229. v2.2.18: Details shows a GameBanana thumbnail above the description, fitted without stretching, and clicking it opens the GameBanana gallery",
                thumb && gallery, "thumb=" + thumb + " gallery=" + gallery + " " + galleryErr);
        }
    }
}
