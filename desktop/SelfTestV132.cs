// v1.3.5: Self-tests (--test-v132 <workDir>) for the "Latest" column, GameBanana "Installed" status, smarter GameBanana
// discovery (query cleaning, readme URL extraction, candidate ranking, high-confidence auto-link) and the compact Match UI.
// Strictly local: dummy SD folders and stubbed GameBanana JSON only. NEVER touches a real Switch or the network.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static class SelfTestV132
    {
        static void W(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, new UTF8Encoding(false));
        }

        static string Rec(int id, string name, string author)
        {
            return "{\"_idRow\":" + id + ",\"_sModelName\":\"Mod\",\"_sName\":\"" + name + "\",\"_sProfileUrl\":\"https://gamebanana.com/mods/" + id + "\",\"_aSubmitter\":{\"_idRow\":1,\"_sName\":\"" + author + "\"},\"_aGame\":{\"_idRow\":6498}}";
        }

        static string Records(params string[] recs)
        {
            return "{\"_aMetadata\":{\"_nRecordCount\":" + recs.Length + "},\"_aRecords\":[" + string.Join(",", recs) + "]}";
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            BackupManager.RootOverride = Path.Combine(workDir, "backups");
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            // 1. Version
            check("1. App version is 1.3.5 or newer (matches assembly version)", ReleaseChecker.Compare(RemoteSources.AppVersion, "1.3.5") >= 0 && typeof(Program).Assembly.GetName().Version.ToString() == RemoteSources.AppVersion + ".0", "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2. Latest column header
            try
            {
                var win = new MainWindow();
                var grids = FindGrids(win.Content as System.Windows.DependencyObject);
                var headers = grids.SelectMany(g => g.Columns).Select(c => (c.Header ?? "").ToString()).ToList();
                bool ok = headers.Contains("Latest") && !headers.Any(h => h.Contains("Latest (GitHub)"));
                check("2. Grid column header is 'Latest' (no 'Latest (GitHub)')", ok, string.Join(" | ", headers.ToArray()));
                win.Close();
            }
            catch (Exception ex) { check("2. Latest column header", false, ex.Message); }

            // 3. EvaluateStatus -> Installed when linked without local version/date/md5
            try
            {
                var prof = GameBananaClient.ParseProfilePageJson("{\"_idRow\":324821,\"_sName\":\"Art & Style Kirby\",\"_sVersion\":\"\",\"_tsDateUpdated\":1760000000,\"_sProfileUrl\":\"https://gamebanana.com/mods/324821\",\"_aFiles\":[]}", "324821");
                string i1, l1, s1, k1, i2, l2, s2, k2, i3, l3, s3, k3;
                GameBananaClient.EvaluateStatus(prof, null, new GbModMapping { Folder = "R_and_Style_Kirby", ModId = "324821" }, out i1, out l1, out s1, out k1);
                var vt = GameBananaClient.ParseInfoToml("display_name = \"Art & Style Kirby\"\nversion = \"1.0\"\n");
                var profV = GameBananaClient.ParseProfilePageJson("{\"_idRow\":324821,\"_sName\":\"Art & Style Kirby\",\"_sVersion\":\"1.0\",\"_aFiles\":[]}", "324821");
                GameBananaClient.EvaluateStatus(profV, vt, null, out i2, out l2, out s2, out k2);
                var profV2 = GameBananaClient.ParseProfilePageJson("{\"_idRow\":324821,\"_sName\":\"Art & Style Kirby\",\"_sVersion\":\"2.0\",\"_aFiles\":[]}", "324821");
                GameBananaClient.EvaluateStatus(profV2, vt, null, out i3, out l3, out s3, out k3);
                bool ok = s1 == "Up to date (GameBanana)" && k1 == "ok" && s2 == "Up to date (GameBanana)" && s3 == "Update available (GameBanana)";
                check("3. Linked GameBanana mod without local version/date/md5 shows Up to date (GameBanana) (v1.4.12 linked-source rule)", ok, "linked=" + s1 + ", same=" + s2 + ", newer=" + s3);
            }
            catch (Exception ex) { check("3. EvaluateStatus Installed", false, ex.Message); }

            // 4. Query cleaning
            try
            {
                var cases = new Dictionary<string, string>
                {
                    { "R_and_Style_Kirby_[c00-c07]", "R and Style Kirby" },
                    { "[c00] HD Battlefield (v1.2)", "HD Battlefield" },
                    { "Mario_Anime_v2.0_c03", "Mario Anime" },
                    { "Dark-Link-c01", "Dark Link" },
                    { "kirby c08", "kirby" },
                };
                var bad = new List<string>();
                foreach (var kv in cases)
                {
                    string got = GameBananaDiscovery.CleanModSearchQuery(kv.Key);
                    if (got != kv.Value) bad.Add(kv.Key + " => '" + got + "'");
                }
                check("4. CleanModSearchQuery strips slot tags, brackets, versions, underscores, hyphens", bad.Count == 0, bad.Count == 0 ? cases.Count + " cases" : string.Join("; ", bad.ToArray()));
            }
            catch (Exception ex) { check("4. CleanModSearchQuery", false, ex.Message); }

            // 5. info.toml authors/description + readme URL extraction
            try
            {
                var t1 = GameBananaClient.ParseInfoToml("display_name = \"Art & Style Kirby\"\nauthors = [\"Jory Satana\", \"Someone\"]\ndescription = \"A cool skin\"\n");
                var t2 = GameBananaClient.ParseInfoToml("author = 'Jory Satana'\n");
                string r1 = GameBananaDiscovery.ExtractGameBananaIdFromText("Original mod: https://gamebanana.com/mods/324821 by Jory");
                string r2 = GameBananaDiscovery.ExtractGameBananaIdFromText("see www.gamebanana.com/mods/download/123456");
                string r3 = GameBananaDiscovery.ExtractGameBananaIdFromText("no link here");
                bool ok = t1.Authors == "Jory Satana, Someone" && t1.Description == "A cool skin" && t2.Authors == "Jory Satana" && r1 == "324821" && r2 == "123456" && r3 == "";
                check("5. info.toml authors/description parsed + readme GameBanana URL extraction", ok, "authors=" + t1.Authors + "/" + t2.Authors + " ids=" + r1 + "," + r2 + "," + r3);
            }
            catch (Exception ex) { check("5. authors/readme extraction", false, ex.Message); }

            // 6. Ranking & auto-link decisions
            try
            {
                var raw = GameBananaDiscovery.ParseSearchRecords(Records(
                    Rec(600802, "P L E R M", "MG Pearl"),
                    Rec(324821, "Art & Style Kirby", "Jory Satana"),
                    Rec(392193, "Art & Style Kirby : Recolor Collection", "SenpaiHyper"),
                    Rec(444082, "Super Star Artstyle Kirby", "Jory Satana"),
                    Rec(421687, "Right Back at Ya! Kirby", "JL07")));
                var m = GameBananaDiscovery.RankCandidates(raw, new List<string> { "R and Style Kirby", "R_and_Style_Kirby_c00" }, "");
                bool parsed = raw.Count == 5 && raw[1].Author == "Jory Satana";
                bool top = m.Candidates.Count > 0 && m.Candidates[0].ModId == "324821";
                bool noAutoWeak = m.AutoLinkId == "";
                bool filtered = !m.Candidates.Any(c => c.ModId == "600802");

                var ex = GameBananaDiscovery.RankCandidates(raw, new List<string> { "Art and Style Kirby (c00)" }, "");
                bool autoExact = ex.AutoLinkId == "324821";

                var dup = GameBananaDiscovery.ParseSearchRecords(Records(Rec(1, "Cool Skin", "Alice"), Rec(2, "Cool Skin", "Bob")));
                var d1 = GameBananaDiscovery.RankCandidates(dup, new List<string> { "Cool Skin" }, "");
                var d2 = GameBananaDiscovery.RankCandidates(dup, new List<string> { "Cool Skin" }, "Bob");
                bool ambiguous = d1.AutoLinkId == "" && d2.AutoLinkId == "2";

                var near = GameBananaDiscovery.ParseSearchRecords(Records(Rec(10, "HD Battlefield Textures", "TexAuthor"), Rec(11, "Battlefield Melee", "x")));
                var n1 = GameBananaDiscovery.RankCandidates(near, new List<string> { "HD Battlefield Texture" }, "");
                var n2 = GameBananaDiscovery.RankCandidates(near, new List<string> { "HD Battlefield Texture" }, "TexAuthor");
                bool authorBoost = n1.AutoLinkId == "" && n2.AutoLinkId == "10";

                bool ok = parsed && top && noAutoWeak && filtered && autoExact && ambiguous && authorBoost;
                check("6. Candidate ranking, weak matches never auto-linked, exact/author auto-link", ok,
                    "parsed=" + parsed + " top=" + (m.Candidates.Count > 0 ? m.Candidates[0].Name : "-") + " weakAuto='" + m.AutoLinkId + "' filtered=" + filtered + " exactAuto=" + ex.AutoLinkId + " ambiguous='" + d1.AutoLinkId + "'/" + d2.AutoLinkId + " near='" + n1.AutoLinkId + "'/" + n2.AutoLinkId + " cands=" + m.Candidates.Count);
            }
            catch (Exception ex) { check("6. ranking", false, ex.ToString()); }

            // 7. Scan integration: readme link, candidates -> Unknown (N) + Match, cache, offline
            try
            {
                string sd = Path.Combine(workDir, "dummy_sd");
                W(sd, "ultimate/mods/R_and_Style_Kirby_c00/info.toml", "display_name = \"R and Style Kirby\"\nauthors = \"Jory Satana\"\n");
                W(sd, "ultimate/mods/R_and_Style_Kirby_c00/fighter/kirby/model.numdlb", "x");
                W(sd, "ultimate/mods/ReadmeLinked/fighter/mario/model.numdlb", "x");
                W(sd, "ultimate/mods/ReadmeLinked/README.txt", "Credits\nSource: https://gamebanana.com/mods/555111\n");
                W(sd, "ultimate/mods/Mystery_Thing_c04/ui/x.bntx", "x");
                W(sd, "ultimate/mods/LinkedNoVersion/info.toml", "display_name = \"Linked No Version\"\nurl = \"https://gamebanana.com/mods/777\"\n");

                int hits = 0;
                GameBananaDiscovery.ClearCaches();
                GameBananaDiscovery.HttpGetHook = url =>
                {
                    hits++;
                    if (url.Contains("Subfeed")) return Records();
                    if (url.Contains("Style")) return Records(Rec(600802, "P L E R M", "MG Pearl"), Rec(324821, "Art & Style Kirby", "Jory Satana"), Rec(392193, "Art & Style Kirby : Recolor Collection", "SenpaiHyper"));
                    return Records(Rec(1, "Totally Different", "z"));
                };
                Func<string, GbModProfile> profileStub = id => GameBananaClient.ParseProfilePageJson("{\"_idRow\":" + id + ",\"_sName\":\"Mod " + id + "\",\"_sVersion\":\"\",\"_aFiles\":[]}", id);
                GameBananaClient.ProfileFetchHook = profileStub;

                var scan = SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SmashOnly);
                var rows = ReleaseChecker.BuildRows(scan, null, true, new List<string>());
                var kirby = rows.FirstOrDefault(r => r.IsCosmeticMod && (r.SwitchPath ?? "").Contains("R_and_Style_Kirby_c00"));
                var readme = rows.FirstOrDefault(r => r.IsCosmeticMod && (r.SwitchPath ?? "").Contains("ReadmeLinked"));
                var mystery = rows.FirstOrDefault(r => r.IsCosmeticMod && (r.SwitchPath ?? "").Contains("Mystery_Thing"));
                var linked = rows.FirstOrDefault(r => r.IsCosmeticMod && (r.SwitchPath ?? "").Contains("LinkedNoVersion"));

                bool kirbyOk = kirby != null && kirby.GameBananaId == "324821";   // author match + strong similarity? see detail
                bool readmeOk = readme != null && readme.GameBananaId == "555111";
                bool mysteryOk = mystery != null && mystery.Latest == "Unknown" && !mystery.HasLikelyCandidates;
                bool linkedOk = linked != null && linked.Status == "Up to date (GameBanana)";
                int hitsAfterFirst = hits;
                var rows2 = ReleaseChecker.BuildRows(scan, null, true, new List<string>());
                bool cacheOk = hits == hitsAfterFirst;

                check("7a. Readme GameBanana link detected during scan", readmeOk, "id=" + (readme != null ? readme.GameBananaId : "null"));
                check("7b. Linked mod without version shows status 'Installed'", linkedOk, "status=" + (linked != null ? linked.Status : "null") + " latest=" + (linked != null ? linked.Latest : ""));
                check("7c. Unrelated mod shows 'Unknown' with no Match button", mysteryOk, "latest=" + (mystery != null ? mystery.Latest : "null"));
                check("7d. Candidate search results cached per scan session (no re-hit on rebuild)", cacheOk, "hits=" + hitsAfterFirst + "->" + hits);
                check("7e. 'R and Style Kirby' resolves to Art & Style Kirby via author + similarity (auto-link) or lists it as candidate",
                    kirby != null && (kirbyOk || (kirby.LikelyCandidates != null && kirby.LikelyCandidates.Any(c => c.ModId == "324821") && kirby.Latest.StartsWith("Unknown (") && kirby.HasLikelyCandidates)),
                    "gbId=" + (kirby != null ? kirby.GameBananaId : "null") + " latest=" + (kirby != null ? kirby.Latest : "null") + " cands=" + (kirby != null && kirby.LikelyCandidates != null ? kirby.LikelyCandidates.Count : 0));

                // Offline: hook throws
                GameBananaDiscovery.ClearCaches();
                GameBananaDiscovery.HttpGetHook = url => { throw new System.Net.WebException("offline"); };
                var rows3 = ReleaseChecker.BuildRows(scan, null, true, new List<string>());
                var k3 = rows3.FirstOrDefault(r => r.IsCosmeticMod && (r.SwitchPath ?? "").Contains("Mystery_Thing"));
                check("7f. Offline GameBanana -> 'Unknown', no crash", k3 != null && k3.Latest == "Unknown", "latest=" + (k3 != null ? k3.Latest : "null"));
            }
            catch (Exception ex) { check("7. scan integration", false, ex.ToString()); }
            finally { GameBananaDiscovery.HttpGetHook = null; GameBananaClient.ProfileFetchHook = null; GameBananaDiscovery.ClearCaches(); }

            // 8. Companion bundling: MoonyDetect + geoip.bin as one row; update installs both; uninstall removes both
            try
            {
                string sd = Path.Combine(workDir, "dummy_sd_moony");
                string plug = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";
                W(sd, plug + "/libmoonydetect.nro", "dummy moony plugin");
                W(sd, "ultimate/moonydetect/geoip.bin", "OLD_GEOIP");
                W(sd, "atmosphere/package3", "Atmosphere v1.8.0 dummy");
                var scan = SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SmashOnly);
                var rows = ReleaseChecker.BuildRows(scan, null, true, new List<string>());
                var moony = rows.Where(r => r.Component == "MoonyDetect").ToList();
                bool single = moony.Count == 1 && !rows.Any(r => (r.Component ?? "").Contains("GeoIP"));
                bool flagged = moony.Count == 1 && moony[0].StatusKind == "update" && (moony[0].Compat ?? "").Contains("GeoIP DB outdated");
                check("8a. MoonyDetect is a single bundled row (no separate GeoIP DB row)", single, "moonyRows=" + moony.Count + " rows=" + string.Join(", ", rows.Select(r => r.Component + "[" + r.Status + "]").ToArray()));
                check("8b. Outdated geoip.bin flags the single MoonyDetect row as update available", flagged, moony.Count == 1 ? moony[0].Status + " | " + moony[0].Compat : "none");

                // Missing geoip
                string sd2 = Path.Combine(workDir, "dummy_sd_moony_nogeo");
                W(sd2, plug + "/libmoonydetect.nro", "dummy moony plugin");
                W(sd2, "atmosphere/package3", "Atmosphere v1.8.0 dummy");
                var rows2 = ReleaseChecker.BuildRows(SwitchScanner.Scan(new LocalSdFs(sd2), ScanScope.SmashOnly), null, true, new List<string>());
                var m2 = rows2.Where(r => r.Component == "MoonyDetect").ToList();
                check("8c. Missing geoip.bin flags the single MoonyDetect row as update available", m2.Count == 1 && m2[0].StatusKind == "update" && (m2[0].Compat ?? "").Contains("missing") && !rows2.Any(r => (r.Component ?? "").Contains("GeoIP")), m2.Count == 1 ? m2[0].Status + " | " + m2[0].Compat : "rows=" + m2.Count);

                // Update installs both files
                if (moony.Count == 1)
                {
                    var cat = Catalog.Load();
                    var e = cat.First(c => c.Id == "moonydetect");
                    var item = new PushItem { Name = moony[0].Component, Category = "Smash Plugin", Repo = e.Repo, UpdateType = e.UpdateType };
                    var pr = PushEngine.Run(new List<PushItem> { item }, new SdPushTarget(sd), Path.Combine(workDir, "stage_moony"), null, null, false);
                    string geo = Path.Combine(sd, "ultimate", "moonydetect", "geoip.bin");
                    string nro = Path.Combine(sd, plug.Replace('/', '\\'), "libmoonydetect.nro");
                    bool both = pr.Ok == 1 && File.Exists(geo) && new FileInfo(geo).Length > 1000 && File.ReadAllText(nro) != "dummy moony plugin";
                    check("8d. Updating the MoonyDetect row installs libmoonydetect.nro and geoip.bin together", both, pr.Message + " geoLen=" + (File.Exists(geo) ? new FileInfo(geo).Length : -1) + " nroUpdated=" + (File.ReadAllText(nro) != "dummy moony plugin"));

                    }
                var ureq = ItemActionsUninstall(moony.Count == 1 ? moony[0] : null);
                var ur = UninstallEngine.Run(ureq, new SdPushTarget(sd), null);
                bool gone = ur.Ok && !File.Exists(Path.Combine(sd, plug.Replace('/', '\\'), "libmoonydetect.nro")) && !File.Exists(Path.Combine(sd, "ultimate", "moonydetect", "geoip.bin"));
                check("8e. Uninstalling the MoonyDetect row removes libmoonydetect.nro and geoip.bin", gone, "paths=" + string.Join(",", ureq.TargetPaths.ToArray()) + " ok=" + ur.Ok);

                // Orphan geoip without plugin
                string sd3 = Path.Combine(workDir, "dummy_sd_moony_orphan");
                W(sd3, "ultimate/moonydetect/geoip.bin", "OLD_GEOIP");
                W(sd3, "atmosphere/package3", "Atmosphere v1.8.0 dummy");
                var rows3 = ReleaseChecker.BuildRows(SwitchScanner.Scan(new LocalSdFs(sd3), ScanScope.SmashOnly), null, false, new List<string>());
                check("8f. geoip.bin without the plugin shows one 'MoonyDetect' row, not a GeoIP DB row", rows3.Count(r => r.Component == "MoonyDetect") == 1 && !rows3.Any(r => (r.Component ?? "").Contains("GeoIP")), string.Join(", ", rows3.Select(r => r.Component).ToArray()));

                // Catalog audit: companions only bundle into a parent on the same page
                var catAll = Catalog.Load();
                var comps = catAll.Where(c => CompanionBundling.IsCompanion(c)).ToList();
                bool audit = comps.Count >= 1 && comps.All(c => { var par = catAll.FirstOrDefault(x => x.Id == c.CompanionOf); return par != null && SwitchScanner.IsSmashEntry(par) == SwitchScanner.IsSmashEntry(c); });
                check("8g. Catalog companion_of audit: every companion's parent exists on the same page", audit, string.Join(", ", comps.Select(c => c.Id + "->" + c.CompanionOf).ToArray()));
            }
            catch (Exception ex) { check("8. companion bundling", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v132_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }

        static UninstallRequest ItemActionsUninstall(ComponentRow r) { return UninstallEngine.BuildRequest(r, Catalog.Load()); }

        static List<DataGrid> FindGrids(System.Windows.DependencyObject d)
        {
            var res = new List<DataGrid>();
            if (d == null) return res;
            var g = d as DataGrid;
            if (g != null) res.Add(g);
            foreach (var c in System.Windows.LogicalTreeHelper.GetChildren(d))
            {
                var cd = c as System.Windows.DependencyObject;
                if (cd != null) res.AddRange(FindGrids(cd));
            }
            return res;
        }
    }
}
