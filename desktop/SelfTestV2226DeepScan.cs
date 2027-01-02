using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    // v2.2.26: lean regression tests for Deep Scan cache-poisoning fixes, compound-word splitting, and false-positive guards.
    public static class SelfTestV2226DeepScan
    {
        public static void Run(Action<string, bool, string> check)
        {
            // 1. CheapPathFracV228 returns -1 (unknown) instead of 0.0 when candidate has no comparable file lists
            {
                var prev = SkinFileMatchV226.ListsHookForTest;
                try
                {
                    var local = new List<KeyValuePair<string, long>>
                    {
                        new KeyValuePair<string, long>("fighter/donkey/model/body/c06/model.numatb", 12000),
                        new KeyValuePair<string, long>("fighter/donkey/model/body/c06/model.numshb", 280000)
                    };
                    SkinFileMatchV226.ListsHookForTest = id => new List<List<KeyValuePair<string, long>>>();
                    double fEmpty = SkinFileMatchV226.CheapPathFracV228(local, "999001");
                    SkinFileMatchV226.ListsHookForTest = id => new List<List<KeyValuePair<string, long>>>
                    {
                        new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>("readme.txt", 100) }
                    };
                    double fNoRoots = SkinFileMatchV226.CheapPathFracV228(local, "999002");
                    check("v2.2.26 CheapPathFracV228 returns -1 when no comparable archive file list exists",
                        fEmpty < 0 && fNoRoots < 0, "empty=" + fEmpty + " noRoots=" + fNoRoots);
                }
                finally { SkinFileMatchV226.ListsHookForTest = prev; }
            }

            // 2. SkinIndexV228.EnsureRaw does not cache empty 0-upload entries on ProfilePage failure
            {
                var prevHook = SkinIndexV228.TextHookForTest;
                var prevBudget = DeepFileMatchV2211.BudgetDeadlineUtc;
                string testId = "999988771";
                try
                {
                    SkinIndexV228.ClearMemoryForTest();
                    DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(-1);
                    SkinIndexV228.TextHookForTest = url => "";
                    var me = SkinIndexV228.EnsureRaw(testId);
                    string diskPath = Path.Combine(SkinIndexV228.Dir, "mod_" + testId + ".txt");
                    bool noPoison = me == null && !File.Exists(diskPath);
                    check("v2.2.26 SkinIndexV228 does not poison cache on transient ProfilePage failure",
                        noPoison, "me=" + (me == null ? "null" : "non-null") + " disk=" + File.Exists(diskPath));
                }
                finally
                {
                    DeepFileMatchV2211.BudgetDeadlineUtc = prevBudget;
                    SkinIndexV228.TextHookForTest = prevHook;
                    SkinIndexV228.ClearMemoryForTest();
                }
            }

            // 3. Compound-word splitting and g&w abbreviation expansion
            {
                string e1 = SourceRankerV2200.ExpandAbbrevV2222("heavenlyskyworld");
                string e2 = SourceRankerV2200.ExpandAbbrevV2222("P5Stadium");
                string e3 = SourceRankerV2200.ExpandAbbrevV2222("DKBananza SmashStyle c02");
                string e4 = SourceRankerV2200.ExpandAbbrevV2222("Uncensored G&W");
                string e5 = SourceRankerV2200.ExpandAbbrevV2222("GanondorfTotK on Seph c01");
                string c6 = SourceRankerV2200.Clean("GalactaKnightc06");
                bool ok = e1.ToLowerInvariant().Contains("heavenly") && e1.ToLowerInvariant().Contains("skyworld")
                    && e2.ToLowerInvariant().Contains("persona 5") && e2.ToLowerInvariant().Contains("stadium")
                    && e3.ToLowerInvariant().Contains("donkey kong") && e3.ToLowerInvariant().Contains("bananza")
                    && e4.ToLowerInvariant().Contains("game and watch")
                    && e5.ToLowerInvariant().Contains("ganondorf") && e5.ToLowerInvariant().Contains("tears of the kingdom")
                    && !c6.ToLowerInvariant().Contains("c06");
                check("v2.2.26 compound folder splitting and g&w expansion", ok,
                    "e1=" + e1 + " | e2=" + e2 + " | e3=" + e3 + " | e4=" + e4 + " | e5=" + e5 + " | c6=" + c6);
            }

            // 4. Moveset page and Bosses/UI-only page penalized when local mod is a cosmetic fighter skin
            {
                var h = new ScanHintsV2200 { Kind = "skin", Fighter = "Steve", Folder = "Herobrine c00", Display = "Herobrine c00" };
                var cMove = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "1", Name = "Herobrine V2.75 [ MOVESET ]" }, BrowseRank = 1 };
                var cSkin = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "2", Name = "Herobrine over Steve" }, Root = "Skins", Sub = "Steve", BrowseRank = 2 };
                SourceRankerV2200.Score(h, cMove);
                SourceRankerV2200.Score(h, cSkin);

                var hBow = new ScanHintsV2200 { Kind = "skin", Fighter = "Bowser", Folder = "Dark Bowser", Display = "Dark Bowser" };
                var cBossUi = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "3", Name = "Dark Giga Bowser UI c01 (ONLY)" }, Root = "Skins", Sub = "Bosses", BrowseRank = 1 };
                SourceRankerV2200.Score(hBow, cBossUi);

                bool ok = cSkin.Confidence > cMove.Confidence && cMove.Confidence < 85 && cBossUi.Confidence < 70;
                check("v2.2.26 moveset and Bosses/UI-only pages penalized for cosmetic skins", ok,
                    "skin=" + cSkin.Confidence + " move=" + cMove.Confidence + " bossUi=" + cBossUi.Confidence);
            }

            // 5. PreferPackNameV2218 never promotes a generic-layout-only weak UI candidate
            {
                var h = new ScanHintsV2200 { Kind = "ui", Folder = "Fire Matchup Screen UI", Display = "Fire Matchup Screen UI" };
                h.PackNamesV2218.Add("VaporWave CSS");
                var cWeak = new RankedCandidateV2200
                {
                    Gb = new GbSearchCandidate { ModId = "10", Name = "VaporWave CSS" },
                    Confidence = 49,
                    Order = 49,
                    Hints = new List<string> { "type: ui ✓", "generic layout only, weak" }
                };
                var res = SourceRankerV2200.PreferPackNameV2218(h, new List<RankedCandidateV2200> { cWeak });
                check("v2.2.26 PreferPackNameV2218 skips generic layout weak candidates",
                    res[0].Confidence == 49 && !res[0].Hints.Contains("pack name matches"),
                    "conf=" + res[0].Confidence + " hints=" + res[0].HintText);
            }

            // 6. Switch Updater USB Bridge catalog entry + Verify files support for independently versioned usb_bridge (1.0.0 in v1.6.0)
            {
                var cat = Catalog.Load();
                var usb = cat.Find(c => c.Id == "switchupdater-usb");
                bool catOk = usb != null && usb.TitleId == "0100000000005755"
                    && usb.Repo == "twoonymice/SwitchUpdaterOverlay"
                    && usb.VersionJsonKey == "usb_bridge"
                    && !usb.IsAssetComponent && (usb.DownloadUrl ?? "").EndsWith("/0100000000005755/exefs.nsp");
                var prevAssets = VerifyFilesV2223.AssetUrlsHookForTest;
                var prevLatest = VerifyFilesV2223.LatestTagHookForTest;
                var prevDl = VerifyFilesV2223.DownloadHookForTest;
                var prevInst = VerifyFilesV2223.InstalledHookForTest;
                try
                {
                    byte[] nspBytes = new byte[] { 0x50, 0x46, 0x53, 0x30, 0x01, 0x02, 0x03, 0x04 };
                    VerifyFilesV2223.LatestTagHookForTest = repo => "v1.6.0";
                    VerifyFilesV2223.AssetUrlsHookForTest = (repo, tag) => tag == "v1.6.0"
                        ? new List<string> { "https://github.com/twoonymice/SwitchUpdaterOverlay/releases/download/v1.6.0/switchupdater-usb-1.0.0.nsp", "https://github.com/twoonymice/SwitchUpdaterOverlay/releases/download/v1.6.0/SwitchUpdaterOverlay-1.6.0-sd.zip" }
                        : new List<string>();
                    VerifyFilesV2223.DownloadHookForTest = (u, _) => nspBytes;
                    VerifyFilesV2223.InstalledHookForTest = r => nspBytes;
                    var row = new ComponentRow { CatalogId = "switchupdater-usb", Component = "Switch Updater USB Bridge", Category = "Sysmodule", Repo = "twoonymice/SwitchUpdaterOverlay", Installed = "1.0.0", SwitchPath = "atmosphere/contents/0100000000005755/exefs.nsp" };
                    var vr = VerifyFilesV2223.VerifyRow(row, null);
                    check("v2.2.26 Switch Updater USB Bridge catalog & Verify files", catOk && vr.Result == VerifyFilesV2223.Verified,
                        "catOk=" + catOk + " verify=" + vr.Result + " (" + vr.Detail + ")");
                }
                finally
                {
                    VerifyFilesV2223.AssetUrlsHookForTest = prevAssets;
                    VerifyFilesV2223.LatestTagHookForTest = prevLatest;
                    VerifyFilesV2223.DownloadHookForTest = prevDl;
                    VerifyFilesV2223.InstalledHookForTest = prevInst;
                }
            }

            // 7. Non-Switch GitHub repo false-positive penalty + reducedeffects/dmg expansion
            {
                var fpRepo = new GhRepoCandidate { FullName = "mwolson/smashingconf-presentation", Description = "Presentation slides for SmashingConf", Stars = 12 };
                int sc = GitHubCandidateScore.ScoreCandidate(fpRepo, "smash-present", "libsmash_present.nro", null);
                string eRed = SourceRankerV2200.ExpandAbbrevV2222("reducedeffects");
                string eDmg = SourceRankerV2200.ExpandAbbrevV2222("EdoSZ Dmg Font");
                bool ok = sc < 50 && eRed.ToLowerInvariant().Contains("reduced") && eRed.ToLowerInvariant().Contains("effects") && eDmg.ToLowerInvariant().Contains("damage");
                check("v2.2.26 non-Switch GitHub FP penalty & reducedeffects/dmg expansion", ok, "sc=" + sc + " eRed=" + eRed + " eDmg=" + eDmg);
            }

            // 8. Hekate RCM payload startup check: skips _ram8GB, validates ICTC + size, atomic write keeping previous file, skips in Emulator Mode
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "sua_hekate_test_" + Guid.NewGuid().ToString("N"));
                string prevFolder = Payloads.FolderOverrideForTest;
                var prevTag = Payloads.LatestTagHookForTestV2226;
                var prevAssets = Payloads.AssetUrlsHookForTestV2226;
                var prevDl = Payloads.DownloadBytesHookForTestV2226;
                var prevEmu = Payloads.EmulatorSkipHookForTestV2226;
                try
                {
                    Directory.CreateDirectory(tmpDir);
                    Payloads.FolderOverrideForTest = tmpDir;
                    Payloads.EmulatorSkipHookForTestV2226 = () => false;
                    byte[] good = new byte[8192];
                    good[0x118] = (byte)'I'; good[0x119] = (byte)'C'; good[0x11A] = (byte)'T'; good[0x11B] = (byte)'C';
                    string oldBin = Path.Combine(tmpDir, "hekate_ctcaer_6.2.0.bin");
                    File.WriteAllBytes(oldBin, good);
                    Payloads.LatestTagHookForTestV2226 = repo => "v6.5.6";
                    Payloads.AssetUrlsHookForTestV2226 = (repo, tag) => new List<string>
                    {
                        "https://github.com/CTCaer/hekate/releases/download/v6.5.6/hekate_ctcaer_6.5.6__ram8GB.bin",
                        "https://github.com/CTCaer/hekate/releases/download/v6.5.6/hekate_ctcaer_6.5.6.bin"
                    };
                    Payloads.DownloadBytesHookForTestV2226 = url => good;
                    bool updated = Payloads.CheckAndUpdateHekateV2226(null);
                    string found = InjectPayloadCatalog.FindHekate() ?? "";
                    bool keptOld = File.Exists(oldBin);
                    bool pickedNew = Path.GetFileName(found).Equals("hekate_ctcaer_6.5.6.bin", StringComparison.OrdinalIgnoreCase);
                    // Reject corrupt payload without touching existing files
                    Payloads.LatestTagHookForTestV2226 = repo => "v6.9.0";
                    Payloads.AssetUrlsHookForTestV2226 = (repo, tag) => new List<string> { "https://github.com/CTCaer/hekate/releases/download/v6.9.0/hekate_ctcaer_6.9.0.bin" };
                    Payloads.DownloadBytesHookForTestV2226 = url => new byte[8192];
                    bool badRejected = !Payloads.CheckAndUpdateHekateV2226(null) && !File.Exists(Path.Combine(tmpDir, "hekate_ctcaer_6.9.0.bin"));
                    // Skip in Emulator Mode
                    Payloads.EmulatorSkipHookForTestV2226 = () => true;
                    Payloads.DownloadBytesHookForTestV2226 = url => good;
                    bool emuSkipped = !Payloads.CheckAndUpdateHekateV2226(null);
                    check("v2.2.26 Hekate RCM payload startup check (standard bin, ICTC validation, atomic, Emulator skip)",
                        updated && keptOld && pickedNew && badRejected && emuSkipped,
                        "upd=" + updated + " old=" + keptOld + " new=" + Path.GetFileName(found) + " badRej=" + badRejected + " emuSkip=" + emuSkipped);
                }
                finally
                {
                    Payloads.EmulatorSkipHookForTestV2226 = prevEmu;
                    Payloads.FolderOverrideForTest = prevFolder;
                    Payloads.LatestTagHookForTestV2226 = prevTag;
                    Payloads.AssetUrlsHookForTestV2226 = prevAssets;
                    Payloads.DownloadBytesHookForTestV2226 = prevDl;
                    try { Directory.Delete(tmpDir, true); } catch { }
                }
            }

            // 10. v2.2.28: upload-level folder / exact file-list evidence picks one upload among several and ignores ambiguous sets
            {
                Func<string, string, string[], UploadMatchV2218.Upload> mk = (id, name, paths) =>
                {
                    var u = new UploadMatchV2218.Upload { Id = id, Name = name };
                    foreach (var p in paths) u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = p });
                    return u;
                };
                string[] red = { "red (Wifi) Training mode/Thanks.txt", "red (Wifi) Training mode/stage/training/a.nutexb", "red (Wifi) Training mode/stage/training/b.nutexb", "red (Wifi) Training mode/ui/replace/stage/c.bntx" };
                string[] green = { "Green (Wifi) Training mode/Thanks.txt", "Green (Wifi) Training mode/stage/training/a.nutexb", "Green (Wifi) Training mode/stage/training/b.nutexb", "Green (Wifi) Training mode/ui/replace/stage/c.bntx", "Green (Wifi) Training mode/stage/shamfight/x.nutexb" };
                string[] blue = { "Blue (Wifi) Training mode/Thanks.txt", "Blue (Wifi) Training mode/stage/training/a.nutexb", "Blue (Wifi) Training mode/ui/replace/stage/c.bntx" };
                var opts = new List<UploadMatchV2218.Option>();
                opts.AddRange(UploadFolderEvidenceV2228.InnerOptions(mk("1", "v2_6_red_wifi_training_mode.7z", red)));
                opts.AddRange(UploadFolderEvidenceV2228.InnerOptions(mk("2", "v2_6_green_wifi_training_mode.7z", green)));
                opts.AddRange(UploadFolderEvidenceV2228.InnerOptions(mk("3", "v2_6_blue_wifi_training_mode.7z", blue)));
                var local = new HashSet<string>(new[] { "thanks.txt", "stage/training/a.nutexb", "stage/training/b.nutexb", "ui/replace/stage/c.bntx" }, StringComparer.OrdinalIgnoreCase);
                bool fh, sh;
                var pick = UploadFolderEvidenceV2228.Choose("red (wifi) training mode", local, opts, out fh, out sh);
                bool fhN, shN;
                var none = UploadFolderEvidenceV2228.Choose("yellow training mode renamed", new HashSet<string>(new[] { "stage/training/a.nutexb", "stage/other/zz.nutexb", "ui/replace/stage/q.bntx" }, StringComparer.OrdinalIgnoreCase), opts, out fhN, out shN);
                // Renamed folder: exact file list still identifies the red upload uniquely (green is a superset).
                bool fh2, sh2;
                var renamed = UploadFolderEvidenceV2228.Choose("my training stage", local, opts, out fh2, out sh2);
                bool ok = pick != null && pick.Upload.Id == "1" && fh && sh && none == null && renamed != null && renamed.Upload.Id == "1" && sh2;
                check("v2.2.28 upload folder / exact file-list evidence selects the matching upload", ok,
                    "pick=" + (pick != null ? pick.Upload.Id : "null") + " none=" + (none != null ? none.Upload.Id : "null") + " renamed=" + (renamed != null ? renamed.Upload.Id : "null"));
            }

            // 9. v2.2.27: corrupt 7z binary header detection + version-stripped compound query + ModMatchDb fighter/overlap guards
            {
                bool corruptOk = DeepFileMatchV2211.IsCorruptArchivePath("7z\u00bc\u00af'\u001c bad")
                    && DeepFileMatchV2211.IsCorruptArchivePath("foo\u0004bar")
                    && !DeepFileMatchV2211.IsCorruptArchivePath("stage/dk_waterfall/model.nutexb");
                var hPack = new ScanHintsV2200 { Folder = "SmashWaveV2 ModPack", Display = "SmashWaveV2 ModPack" };
                var qs = SourceRankerV2200.Queries(hPack, true);
                bool packQ = qs.Any(q => string.Equals(q, "SmashWave ModPack", StringComparison.OrdinalIgnoreCase))
                    && qs.Any(q => string.Equals(q, "SmashWave", StringComparison.OrdinalIgnoreCase));
                var hPeach = new ScanHintsV2200 { Folder = "black void removal peach", Display = "black void removal peach", Fighter = "Peach" };
                bool guardOk = !ModMatchDbV2225.HasDistinctiveWordOverlapV2227(hPeach, "Booby Peach")
                    && ModMatchDbV2225.HasDistinctiveWordOverlapV2227(hPeach, "Black Void Removal + Dress Fix")
                    && ModMatchDbV2225.IsDbFighterMismatchV2227(new ScanHintsV2200 { Fighter = "Daisy" }, "Booby Peach")
                    && !ModMatchDbV2225.IsDbFighterMismatchV2227(hPeach, "Black Void Removal + Dress Fix");
                check("v2.2.27 corrupt 7z filter, version-stripped query, and ModMatchDb subset/fighter guards",
                    corruptOk && packQ && guardOk,
                    "corruptOk=" + corruptOk + " packQ=" + packQ + " guardOk=" + guardOk);
            }
        }
    }
}
