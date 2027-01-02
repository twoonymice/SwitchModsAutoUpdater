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

            string uploadErr = "";
            bool emmiUpload = false, colorUpload = false, uploadPersist = false, uploadPrompt = false, uploadReplace = false;
            string mapPathU = GameBananaClient.MappingPath;
            byte[] oldMapU = null;
            bool hadMapU = false;
            try
            {
                hadMapU = System.IO.File.Exists(mapPathU);
                if (hadMapU) oldMapU = System.IO.File.ReadAllBytes(mapPathU);
                UploadMatchV2218.ResetForTest();
                Func<string, string, string[], UploadMatchV2218.Upload> up = (id, name, paths) =>
                {
                    var u = new UploadMatchV2218.Upload { Id = id, Name = name, Url = "https://gamebanana.com/dl/" + id };
                    foreach (var path in paths)
                    {
                        uint crc = 10;
                        string p = path;
                        int cut = p.IndexOf('|');
                        if (cut >= 0) { crc = uint.Parse(p.Substring(cut + 1)); p = p.Substring(0, cut); }
                        u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = p, Size = 100, HasCrc = cut >= 0, Crc32 = cut >= 0 ? crc : 0 });
                    }
                    u.File = new GbFileInfo { FileId = id, FileName = name, DownloadUrl = u.Url };
                    return u;
                };
                var emmi = new List<UploadMatchV2218.Upload> {
                    up("596142", "emmi_ridley.rar", new[] { "E.M.M.I. Ridley/fighter/ridley/model/body/c07/model.numdlb", "E.M.M.I. Ridley/ui/replace/chara/chara_1/chara_1_ridley_07.bntx" }),
                    up("596143", "emmi_ridley_effects.rar", new[] { "E.M.M.I. Ridley Effects/effect/fighter/ridley/ef_ridley.eff" })
                };
                var colors = new List<UploadMatchV2218.Upload> {
                    up("10", "mario_red.zip", new[] { "Red/fighter/mario/model/body/c00/def.nutexb|111" }),
                    up("11", "mario_blue.zip", new[] { "Blue/fighter/mario/model/body/c00/def.nutexb|222" }),
                    up("12", "mario_slots.zip", new[] { "Slot 3/fighter/mario/model/body/c03/def.nutexb|333" })
                };
                var packs = new List<UploadMatchV2218.Upload> {
                    up("20", "all_variants.zip", new[] {
                        "Pack/Mario/fighter/mario/model/body/c00/model.numdlb",
                        "Pack/Luigi/fighter/luigi/model/body/c00/model.numdlb",
                        "Pack/Without effects/fighter/luigi/model/body/c00/model.numdlb|5" })
                };
                var localU = new Dictionary<string, UploadMatchV2218.Source>(StringComparer.OrdinalIgnoreCase);
                Func<string, string, uint, UploadMatchV2218.Source> srcU = (folder, path, crc) =>
                {
                    var x = new UploadMatchV2218.Source { Folder = folder };
                    x.Files[path] = 100;
                    x.Crc = p => crc;
                    localU[folder] = x;
                    return x;
                };
                var pagesU = new Dictionary<string, List<UploadMatchV2218.Upload>>();
                pagesU["297268"] = emmi; pagesU["500"] = colors; pagesU["600"] = packs; pagesU["700"] = colors;
                UploadMatchV2218.UploadsHookForTest = id => { List<UploadMatchV2218.Upload> l; return pagesU.TryGetValue(id, out l) ? l : new List<UploadMatchV2218.Upload>(); };
                UploadMatchV2218.SourceHookForTest = folder => { UploadMatchV2218.Source x; return localU.TryGetValue(folder, out x) ? x : new UploadMatchV2218.Source { Folder = folder }; };

                srcU("E.M.M.I. Ridley effects", "effect/fighter/ridley/ef_ridley.eff", 10);
                srcU("E.M.M.I. Ridley", "fighter/ridley/model/body/c07/model.numdlb", 10);
                var er = UploadMatchV2218.Identify("E.M.M.I. Ridley effects", "297268", null, true);
                var mr = UploadMatchV2218.Identify("E.M.M.I. Ridley", "297268", null, true);
                emmiUpload = er.Link.Resolved && er.Link.FileId == "596143" && er.Link.Subfolder == "E.M.M.I. Ridley Effects/"
                    && mr.Link.Resolved && mr.Link.FileId == "596142"
                    && UploadMatchV2218.DisplayLink("E.M.M.I. Ridley", er.Link).Contains("Effects")
                    && UploadMatchV2218.DisplayLink("E.M.M.I. Ridley", er.Link).Contains("emmi_ridley_effects.rar");

                srcU("My recolor", "fighter/mario/model/body/c00/def.nutexb", 222);
                srcU("Third slot", "fighter/mario/model/body/c03/def.nutexb", 333);
                srcU("Luigi pack", "fighter/luigi/model/body/c00/model.numdlb", 10);
                var cr = UploadMatchV2218.Identify("My recolor", "500", null, true);
                var sr = UploadMatchV2218.Identify("Third slot", "500", null, true);
                var pr = UploadMatchV2218.Identify("Luigi pack", "600", null, true);
                colorUpload = cr.Link.Resolved && cr.Link.FileId == "11" && sr.Link.Resolved && sr.Link.FileId == "12"
                    && pr.Link.Resolved && pr.Link.FileId == "20" && pr.Link.Subfolder == "Pack/Luigi/";
                if (!colorUpload) uploadErr += " color=" + cr.Link.FileId + "/" + cr.Link.Status + " slot=" + sr.Link.FileId + "/" + sr.Link.Status + " pack=" + pr.Link.Subfolder + "/" + pr.Link.Status;

                GameBananaClient.SaveMappings(new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase));
                var savedU = new GbModMapping { Folder = "E.M.M.I. Ridley effects", ModId = "297268", Name = "E.M.M.I. Ridley" };
                GameBananaClient.SaveSingleMapping(savedU);
                UploadMatchV2218.ResetForTest();
                var loadedU = UploadMatchV2218.GetMapping("E.M.M.I. Ridley effects");
                uploadPersist = loadedU != null && loadedU.Upload != null && loadedU.Upload.FileId == "596143"
                    && loadedU.Upload.FileName == "emmi_ridley_effects.rar" && loadedU.Upload.Subfolder == "E.M.M.I. Ridley Effects/";

                // Same id renamed: keep the same upload.
                emmi[1].Name = "renamed_effects.rar"; emmi[1].File.FileName = "renamed_effects.rar";
                var renamedU = UploadMatchV2218.Resolve(loadedU, null, true);
                // Replaced by a new upload id: re-match to the replacement effects upload.
                pagesU["297268"] = new List<UploadMatchV2218.Upload> {
                    emmi[0],
                    up("700001", "emmi_ridley_effects_v2.rar", new[] { "New effects/effect/fighter/ridley/ef_ridley.eff" })
                };
                var replacedU = UploadMatchV2218.Resolve(loadedU, null, true);
                uploadReplace = renamedU.Link.Resolved && renamedU.Link.FileId == "596143" && renamedU.Link.FileName == "renamed_effects.rar"
                    && replacedU.Link.Resolved && replacedU.Link.FileId == "700001" && replacedU.Link.Subfolder == "New effects/";

                var unknownU = srcU("Unknown recolor", "fighter/mario/model/body/c00/def.nutexb", 999);
                unknownU.Crc = null;
                var profileU = new GbModProfile { ModId = "700", Name = "Mario colors" };
                foreach (var x in colors) profileU.Files.Add(x.File);
                // v2.2.25: an ambiguous-upload warning is saved after a completed check with the page's uploads.
                var initialU = new GbModMapping { Folder = "Unknown recolor", ModId = "700", Name = "Mario colors" };
                UploadMatchV2218.PrepareSave(initialU, profileU, true);
                GameBananaClient.SaveSingleMapping(initialU);
                var ambU = UploadMatchV2218.GetMapping("Unknown recolor");
                int promptsU = 0;
                UploadMatchV2218.PromptHookForTest = (folder, labels) => { promptsU++; return -1; };
                var cancelledU = UploadMatchV2218.ChooseForExisting(null, "Unknown recolor", profileU);
                var stillU = UploadMatchV2218.GetMapping("Unknown recolor");
                UploadMatchV2218.PromptHookForTest = (folder, labels) =>
                {
                    promptsU++;
                    for (int i = 0; i < labels.Count; i++) if (labels[i].Contains("mario_blue.zip")) return i;
                    return -1;
                };
                var pickedU = UploadMatchV2218.ChooseForExisting(null, "Unknown recolor", profileU);
                var pickedSavedU = UploadMatchV2218.GetMapping("Unknown recolor");
                uploadPrompt = ambU != null && ambU.ModId == "700" && ambU.Upload != null && ambU.Upload.Ambiguous
                    && promptsU == 2 && cancelledU == null && stillU != null && stillU.ModId == "700" && stillU.Upload.Ambiguous
                    && pickedU != null && pickedU.FileId == "11" && pickedSavedU.Upload != null && pickedSavedU.Upload.Manual && pickedSavedU.Upload.FileId == "11";
            }
            catch (Exception ex) { uploadErr += ex.ToString(); }
            finally
            {
                UploadMatchV2218.UploadsHookForTest = null;
                UploadMatchV2218.SourceHookForTest = null;
                UploadMatchV2218.PromptHookForTest = null;
                UploadMatchV2218.ResetForTest();
                try
                {
                    if (hadMapU) System.IO.File.WriteAllBytes(mapPathU, oldMapU);
                    else if (System.IO.File.Exists(mapPathU)) System.IO.File.Delete(mapPathU);
                    SourceLinkSnapshotV189.Invalidate();
                }
                catch { }
            }
            check("232. v2.2.18: an E.M.M.I. Ridley-style add-on links to the effects upload, and the main folder links to the main upload", emmiUpload, uploadErr);
            check("233. v2.2.18: color and slot variants, including variant subfolders inside one archive, link to the matching upload", colorUpload, uploadErr);
            check("234. v2.2.18: the upload-level link persists and reloads, and a renamed or replaced upload is matched again", uploadPersist && uploadReplace, "persist=" + uploadPersist + " replace=" + uploadReplace + " " + uploadErr);
            check("235. v2.2.18: an ambiguous upload keeps the page link and prompts the user to choose", uploadPrompt, uploadErr);

            // 243. v2.2.18: without CRC32 proof, a same-slot title match stays ahead of an image-boosted candidate with fewer files in another slot.
            bool slotPref = false; string slotErr = "";
            try
            {
                Func<string, string, int, double, RankedCandidateV2200> mk = (id, hint, conf, order) =>
                {
                    var c = new RankedCandidateV2200 { Confidence = conf, Order = order };
                    c.Gb = new GbSearchCandidate { ModId = id, Name = id };
                    c.Hints.Add(hint);
                    return c;
                };
                var hSkin = new ScanHintsV2200 { Kind = "skin", Folder = "Dark Bowser" };
                var otherSlot = mk("654269", "25/26 files match archive (paths + name agree) ✓ · title ✓ · image match (84%)", 93, 130);
                var right = mk("436618", "26/26 files match archive (paths + name agree, same slot) ✓ · title ✓", 92, 120);
                var res1 = SourceRankerV2200.PreferSameSlotUnverifiedV2218(hSkin, new List<RankedCandidateV2200> { otherSlot, right });
                var proven = mk("1", "26/26 files match archive (4/4 checksums ✓) · title ✓", 100, 300);
                var res2 = SourceRankerV2200.PreferSameSlotUnverifiedV2218(hSkin, new List<RankedCandidateV2200> { proven, right });
                slotPref = res1[0].Gb.ModId == "436618" && res2[0].Gb.ModId == "1";
                if (!slotPref) slotErr = "first=" + res1[0].Gb.ModId + " proven=" + res2[0].Gb.ModId;
            }
            catch (Exception ex) { slotErr = ex.ToString(); }
            check("243. v2.2.18: without CRC32 proof, a same-slot title match stays ahead of an image-boosted candidate in another slot", slotPref, slotErr);

            // 244-245. v2.2.18 extra download consent
            bool consentText = false, consentChoice = false; string consentErr = "";
            try
            {
                ExtraCheckConsentV2218.FreeBytesOverrideForTest = 11L * 1024 * 1024 * 1024;
                ExtraCheckConsentV2218.AlwaysOverrideForTest = 0;
                var one = new List<ExtraCheckV2218> { new ExtraCheckV2218 { Folder = "Dark Bowser", Bytes = 68L * 1024 * 1024, Reason = "rar" } };
                string d = ExtraCheckConsentV2218.Describe(one, false);
                string b = ExtraCheckConsentV2218.Describe(new List<ExtraCheckV2218> {
                    new ExtraCheckV2218 { Folder = "A", Bytes = 200L * 1024 * 1024 },
                    new ExtraCheckV2218 { Folder = "B", Bytes = 140L * 1024 * 1024 } }, true);
                consentText = d.Contains("68") && d.Contains("deleted right after") && d.Contains("temporary storage")
                    && b.StartsWith("2 mods could be checked more thoroughly") && b.Contains("340 MB total");
                int prompts = 0;
                ExtraCheckConsentV2218.PromptHookForTest = text => { prompts++; return 1; };
                bool allowed = ExtraCheckConsentV2218.Ask(null, one, false);
                bool always = ExtraCheckConsentV2218.AlwaysBytes() >= 68L * 1024 * 1024 && ExtraCheckConsentV2218.PreApproved(60L * 1024 * 1024);
                ExtraCheckConsentV2218.PromptHookForTest = text => { prompts++; return 2; };
                bool skipped = !ExtraCheckConsentV2218.Ask(null, one, true);
                ExtraCheckConsentV2218.FreeBytesOverrideForTest = 2L * 1024 * 1024 * 1024 + 10L * 1024 * 1024;
                bool low = ExtraCheckConsentV2218.LowDiskBlocks(68L * 1024 * 1024) && ExtraCheckConsentV2218.Describe(one, false).Contains("can't be allowed");
                ExtraCheckConsentV2218.PromptHookForTest = text => 0;
                bool lowDenied = !ExtraCheckConsentV2218.Ask(null, one, false);
                consentChoice = allowed && always && skipped && low && lowDenied && prompts == 2;
                if (!consentChoice) consentErr = "allowed=" + allowed + " always=" + always + " skipped=" + skipped + " low=" + low + " lowDenied=" + lowDenied;
                if (!consentText) consentErr += " single=" + d + " batch=" + b;
            }
            catch (Exception ex) { consentErr = ex.ToString(); }
            finally
            {
                ExtraCheckConsentV2218.PromptHookForTest = null;
                ExtraCheckConsentV2218.FreeBytesOverrideForTest = -1;
                ExtraCheckConsentV2218.AlwaysOverrideForTest = -1;
            }
            check("244. v2.2.18: extra-check prompt shows size, temporary storage, free space and that the temp file is deleted", consentText, consentErr);
            check("245. v2.2.18: Allow once / Always / Skip choices, and low disk disables allowing", consentChoice, consentErr);
        }
    }
}
