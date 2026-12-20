// v1.4.13: Self-tests (--test-v1413): binary fingerprinting (embedded GitHub URLs, known symbols, NRO/OVL ASET NACP metadata,
// SD + FTP read paths), live GitHub candidate confidence scoring, and the LinkSourceDialog green Suggested Sources panel
// with confidence badges on suggested sources and live GitHub matches.
// Strictly local: temp folders + an in-memory fake FTP filesystem only; never contacts the Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1413
    {
        static void Pump(DispatcherObject d) { d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); d.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { })); d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static string Hex(Brush b) { var s = b as SolidColorBrush; return s == null ? "" : s.Color.ToString(); }

        static byte[] BuildNro(string body, string title, string author, string version, bool withAsset, int padTo)
        {
            var ms = new MemoryStream();
            var head = new byte[0x80];
            ms.Write(head, 0, head.Length);
            var bb = Encoding.ASCII.GetBytes(body);
            ms.Write(bb, 0, bb.Length);
            while (padTo > 0 && ms.Length < padTo) ms.WriteByte(0);
            long nroSize = ms.Length;
            if (withAsset)
            {
                var aset = new byte[0x38];
                aset[0] = (byte)'A'; aset[1] = (byte)'S'; aset[2] = (byte)'E'; aset[3] = (byte)'T';
                BitConverter.GetBytes((ulong)0x38).CopyTo(aset, 0x18);
                BitConverter.GetBytes((ulong)0x4000).CopyTo(aset, 0x20);
                ms.Write(aset, 0, aset.Length);
                var nacp = new byte[0x4000];
                var t = Encoding.UTF8.GetBytes(title ?? ""); Array.Copy(t, 0, nacp, 0, Math.Min(t.Length, 0x1FF));
                var a = Encoding.UTF8.GetBytes(author ?? ""); Array.Copy(a, 0, nacp, 0x200, Math.Min(a.Length, 0xFF));
                var v = Encoding.UTF8.GetBytes(version ?? ""); Array.Copy(v, 0, nacp, 0x3060, Math.Min(v.Length, 0xF));
                ms.Write(nacp, 0, nacp.Length);
            }
            var all = ms.ToArray();
            all[0x10] = (byte)'N'; all[0x11] = (byte)'R'; all[0x12] = (byte)'O'; all[0x13] = (byte)'0';
            BitConverter.GetBytes((uint)nroSize).CopyTo(all, 0x18);
            return all;
        }

        static void WriteFile(string root, string rel, byte[] data)
        {
            string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllBytes(p, data);
        }

        const string Plugins = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };

            check("1. App version is 1.4.13", RemoteSources.AppVersion == "1.4.14" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.14.0",
                "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // 2. symbol fingerprint
            FingerprintResult lat = null;
            try
            {
                var bin = BuildNro("....\0_ZN16ssbu_online_deluxe24ssbu_online_deluxe_set_render_config\0libnx_over something\0https://github.com/rust-lang/rust/issues\0https://github.com/skyline-dev/skyline\0", "", "", "", false, 0);
                lat = BinaryFingerprint.InspectBytes(bin, "libultimate_latency.nro");
                var top = lat.CandidateSources.FirstOrDefault();
                bool ok = lat.Ok && top != null && top.Repo == "saad-script/ssbu-online-deluxe" && top.Confidence >= 88 && top.Confidence <= 95
                    && lat.DetectedSignals.Any(s => s == "Found symbol: ssbu_online_deluxe_set_render_config")
                    && !lat.CandidateSources.Any(c => c.Repo.StartsWith("rust-lang") || c.Repo.StartsWith("skyline-dev"))
                    && lat.StatusLine.Contains("ssbu_online_deluxe_set_render_config")
                    && lat.CandidateSources.All(c => c.Confidence >= 0 && c.Confidence <= 100);
                check("2. Binary fingerprint: ssbu_online_deluxe_set_render_config -> saad-script/ssbu-online-deluxe (~88-92%), stdlib URLs ignored", ok,
                    "top=" + (top != null ? top.Repo + "@" + top.Confidence : "none") + " signals=" + string.Join(" | ", lat.DetectedSignals.ToArray()) + " status=" + lat.StatusLine);
            }
            catch (Exception ex) { check("2. symbol fingerprint", false, ex.ToString()); }

            // 3. embedded GitHub URLs, filtering stdlib + SN0W
            try
            {
                var bin = BuildNro("src\0https://github.com/rust-lang/cargo\0 https://github.com/SomeAuthor/CoolPlugin/releases/tag/v1.0 \0https://github.com/SN0W-deleter/ssbu-online-deluxe\0git+https://github.com/switchbrew/libnx\0", "", "", "", false, 0);
                var r = BinaryFingerprint.InspectBytes(bin, "libcool.nro");
                var top = r.CandidateSources.FirstOrDefault();
                bool ok = r.EmbeddedRepos.Count == 1 && r.EmbeddedRepos[0] == "SomeAuthor/CoolPlugin" && top != null && top.Repo == "SomeAuthor/CoolPlugin" && top.Confidence >= 94 && top.Confidence <= 98
                    && r.DetectedSignals.Any(s => s.Contains("github.com/SomeAuthor/CoolPlugin")) && r.ImprovedSearchQuery.Length > 0;
                check("3. Binary fingerprint: embedded github.com/<owner>/<repo> URL -> ~96% candidate; rust-lang / skyline / libnx / SN0W URLs filtered", ok,
                    "repos=" + string.Join(",", r.EmbeddedRepos.ToArray()) + " top=" + (top != null ? top.Repo + "@" + top.Confidence : "none") + " q=" + r.ImprovedSearchQuery);
            }
            catch (Exception ex) { check("3. embedded url", false, ex.ToString()); }

            // 4. NACP title / author
            FingerprintResult nacp = null;
            try
            {
                var bin = BuildNro("homebrew code without symbols\0", "Awesome Tool", "Cool Dev", "1.2.3", true, 0);
                nacp = BinaryFingerprint.InspectBytes(bin, "AwesomeTool.nro");
                bool ok = nacp.IsNro && nacp.NacpTitle == "Awesome Tool" && nacp.NacpAuthor == "Cool Dev" && nacp.NacpVersion == "1.2.3"
                    && nacp.DetectedSignals.Any(s => s.StartsWith("Found NACP title: Awesome Tool")) && nacp.DetectedSignals.Any(s => s == "Found NACP author: Cool Dev")
                    && nacp.ImprovedSearchQuery == "Awesome Tool switch";
                check("4. Binary fingerprint: NRO/OVL ASET NACP title + author + version detected, improved search query from title", ok,
                    "nro=" + nacp.IsNro + " title=" + nacp.NacpTitle + " author=" + nacp.NacpAuthor + " ver=" + nacp.NacpVersion + " q=" + nacp.ImprovedSearchQuery + " signals=" + string.Join(" | ", nacp.DetectedSignals.ToArray()));
            }
            catch (Exception ex) { check("4. nacp", false, ex.ToString()); }

            // 5. smash_present refined query, nx_over legacy note, empty/garbage safe
            try
            {
                var sp = BinaryFingerprint.InspectBytes(BuildNro("\0smash_present_update\0", "", "", "", false, 0), "libsmash_present.nro");
                var nx = BinaryFingerprint.InspectBytes(BuildNro("\0libnx_over\0", "", "", "", false, 0), "libnx_over.nro");
                var empty = BinaryFingerprint.InspectBytes(new byte[0], "x.nro");
                var junk = BinaryFingerprint.InspectBytes(new byte[] { 1, 2, 3, 4 }, "x.nro");
                var moon = BinaryFingerprint.InspectBytes(BuildNro("\0moonydetect\0", "", "", "", false, 0), "libmoonydetect.nro");
                bool ok = sp.ImprovedSearchQuery == "smash-present" && sp.DetectedSignals.Any(s => s.Contains("smash_present"))
                    && nx.CandidateSources.Any(c => c.Repo == "saad-script/ssbu-online-deluxe" && c.Note.Contains("v1.4.3") && c.Note.Contains("v2.0.0"))
                    && !empty.Ok && junk.Ok && junk.CandidateSources.Count == 0
                    && moon.CandidateSources.Any(c => c.Repo == "twoonymice/MoonyDetect");
                check("5. smash_present -> refined query 'smash-present'; nx_over -> Online Deluxe legacy note; moonydetect; empty/garbage safe", ok,
                    "sp=" + sp.ImprovedSearchQuery + " nx=" + string.Join(",", nx.CandidateSources.Select(c => c.Repo + ":" + c.Note).ToArray()) + " emptyOk=" + empty.Ok + " junk=" + junk.CandidateSources.Count);
            }
            catch (Exception ex) { check("5. other signatures", false, ex.ToString()); }

            // 6. SD card read path (LocalSdFs) incl. big file whose ASET is past the 6 MB cap
            string sd = Path.Combine(workDir, "mock_sd");
            try { if (Directory.Exists(sd)) Directory.Delete(sd, true); } catch { }
            try
            {
                WriteFile(sd, Plugins + "/libultimate_latency.nro", BuildNro("\0ssbu_online_deluxe_set_render_config\0", "", "", "", false, 0));
                WriteFile(sd, "switch/BigApp/BigApp.nro", BuildNro("\0big app\0", "Big App", "Big Author", "2.0", true, BinaryFingerprint.MaxScanBytes + 1024 * 1024));
                Directory.CreateDirectory(Path.Combine(sd, "bootloader"));
                var fs = new LocalSdFs(sd);
                var row = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", SwitchPath = Plugins + "/libultimate_latency.nro" };
                string p1 = BinaryFingerprint.BinaryPathForRow(row);
                var r1 = BinaryFingerprint.InspectFs(fs, p1);
                var r2 = BinaryFingerprint.InspectFs(fs, "switch/BigApp/BigApp.nro");
                var r3 = BinaryFingerprint.InspectFs(fs, "switch/missing.nro");
                bool ok = p1 == Plugins + "/libultimate_latency.nro" && r1.Ok && r1.Source == "SD card" && r1.CandidateSources.Any(c => c.Repo == "saad-script/ssbu-online-deluxe")
                    && r2.Ok && r2.BytesScanned == BinaryFingerprint.MaxScanBytes && r2.NacpTitle == "Big App" && r2.NacpAuthor == "Big Author"
                    && !r3.Ok && r3.StatusLine.StartsWith("Binary fingerprint:");
                check("6. SD card fingerprint read (read-only): latency plugin matched; >6 MB app capped but NACP read from ASET at end; missing file safe", ok,
                    "p1=" + p1 + " r1=" + r1.StatusLine + " r2 bytes=" + r2.BytesScanned + " title=" + r2.NacpTitle + " r3=" + r3.Error);
            }
            catch (Exception ex) { check("6. SD read path", false, ex.ToString()); }

            // 7. FTP read path: InspectFs through an FtpFs subclass backed by the mock folder (no network)
            try
            {
                var ftp = new FileBackedFtpFs(sd);
                var r1 = BinaryFingerprint.InspectFs(ftp, Plugins + "/libultimate_latency.nro");
                var r2 = BinaryFingerprint.InspectFs(ftp, "switch/BigApp/BigApp.nro");
                bool ok = r1.Ok && r1.Source == "Wi-Fi FTP" && r1.CandidateSources.Any(c => c.Repo == "saad-script/ssbu-online-deluxe")
                    && r2.Ok && r2.NacpTitle == "Big App" && ftp.Reads > 0 && ftp.RangeReads > 0;
                check("7. Wi-Fi FTP fingerprint read path (FtpFs): same matches as SD; big-file NACP via range read", ok,
                    "r1=" + r1.StatusLine + " src=" + r1.Source + " r2 title=" + r2.NacpTitle + " reads=" + ftp.Reads + " range=" + ftp.RangeReads);
            }
            catch (Exception ex) { check("7. FTP read path", false, ex.ToString()); }

            // 8-9. GitHub candidate confidence scoring
            try
            {
                var close = new GhRepoCandidate { FullName = "someone/UltimateLatency", Description = "Latency plugin for Smash Ultimate on Switch", Stars = 40 };
                var weak = new GhRepoCandidate { FullName = "other/random-website-theme", Description = "A CSS theme", Stars = 2 };
                var medium = new GhRepoCandidate { FullName = "abc/ultimate-tools", Description = "tools", Stars = 5 };
                int sc = GitHubCandidateScore.ScoreCandidate(close, "Ultimate Latency", "libultimate_latency.nro", null);
                int sw = GitHubCandidateScore.ScoreCandidate(weak, "Ultimate Latency", "libultimate_latency.nro", null);
                int sm = GitHubCandidateScore.ScoreCandidate(medium, "Ultimate Latency", "libultimate_latency.nro", null);
                var fpBoost = GitHubCandidateScore.ScoreCandidate(new GhRepoCandidate { FullName = "saad-script/ssbu-online-deluxe", Description = "", Stars = 100 }, "Ultimate Latency", "libultimate_latency.nro", lat);
                var noBoost = GitHubCandidateScore.ScoreCandidate(new GhRepoCandidate { FullName = "saad-script/ssbu-online-deluxe", Description = "", Stars = 100 }, "Ultimate Latency", "libultimate_latency.nro", null);
                bool range = new[] { sc, sw, sm, fpBoost, noBoost }.All(x => x >= 0 && x <= 100);
                check("8. ScoreCandidate: closer repo names score higher than weak matches (0-100); binary fingerprint evidence boosts the matching repo",
                    range && sc > sm && sm > sw && sc >= 60 && sw < 60 && fpBoost > noBoost,
                    "close=" + sc + " medium=" + sm + " weak=" + sw + " fpBoost=" + fpBoost + " noBoost=" + noBoost);

                var ranked = GitHubCandidateScore.Rank(new List<GhRepoCandidate> { weak, new GhRepoCandidate { FullName = "SN0W-x/ssbu-online-deluxe-sn0w", Stars = 999 }, medium, close }, "Ultimate Latency", "libultimate_latency.nro", null);
                bool sorted = ranked.Count == 3 && ranked[0] == close && ranked[1] == medium && ranked[2] == weak && ranked[0].Confidence >= ranked[1].Confidence && ranked[1].Confidence >= ranked[2].Confidence;
                check("9. Live GitHub matches ranked highest confidence first; SN0W fork never listed", sorted,
                    string.Join(", ", ranked.Select(c => c.FullName + "@" + c.Confidence).ToArray()));
            }
            catch (Exception ex) { check("8-9. scoring", false, ex.ToString()); }

            // 10-13. LinkSourceDialog UI
            try
            {
                SourceLinks.CustomPathOverride = Path.Combine(workDir, "custom_sources.json");
                string json = "{\"items\":[" +
                    "{\"full_name\":\"other/random-website-theme\",\"description\":\"A CSS theme\",\"stargazers_count\":2,\"fork\":false,\"archived\":false}," +
                    "{\"full_name\":\"saad-script/ssbu-online-deluxe\",\"description\":\"SSBU Online Deluxe for Smash Ultimate Switch\",\"stargazers_count\":300,\"fork\":false,\"archived\":false}," +
                    "{\"full_name\":\"SN0W-x/ssbu-online-deluxe-sn0w\",\"description\":\"fork\",\"stargazers_count\":50,\"fork\":true,\"archived\":false}," +
                    "{\"full_name\":\"someone/UltimateLatency\",\"description\":\"Latency plugin for Smash Ultimate on Switch\",\"stargazers_count\":40,\"fork\":false,\"archived\":false}]}";
                GitHubRepoSearch.FetchHook = q => json;
                BinaryFingerprint.FsProvider = null;
                var latRow = new ComponentRow { Component = "Ultimate Latency", CatalogId = "ultimate-latency", Category = "Smash Plugin", Status = "Bundled / Custom", StatusKind = "bundled", OnSwitch = "yes", SwitchPath = Plugins + "/libultimate_latency.nro" };
                BinaryFingerprint.InspectHook = r => BinaryFingerprint.InspectBytes(BuildNro("\0ssbu_online_deluxe_set_render_config\0", "", "", "", false, 0), "libultimate_latency.nro");
                var dlg = new LinkSourceDialog(null, latRow, null, null);
                dlg.WindowStartupLocation = WindowStartupLocation.Manual; dlg.Left = -20000; dlg.Top = -20000; dlg.ShowInTaskbar = false; dlg.ShowActivated = false;
                bool scanning = dlg.FingerprintText != null && dlg.FingerprintText.Text == "Scanning binary fingerprint…";
                dlg.Show();
                for (int i = 0; i < 80 && (dlg.GhCandidates.Count == 0 || !dlg.FingerprintDone); i++) { Pump(dlg); Thread.Sleep(50); }
                for (int i = 0; i < 10; i++) { Pump(dlg); Thread.Sleep(20); }
                Pump(dlg);
                string bg = Hex(dlg.SuggestionsBox.Background), bd = Hex(dlg.SuggestionsBox.BorderBrush);
                bool green = dlg.SuggestionsHighlighted && bg == "#CC113526" && bd == "#FF22C55E" && dlg.SuggestionsBox.BorderThickness.Left == 1.5
                    && dlg.SuggestionsHeader.Text == "Suggested Sources — Most Likely" && Hex(dlg.SuggestionsHeader.Foreground) == "#FF4ADE80";
                check("10. LinkSourceDialog: Suggested Sources panel highlighted green (emerald background #CC113526, border #22C55E 1.5, header 'Suggested Sources — Most Likely') when suggestions exist",
                    green, "highlighted=" + dlg.SuggestionsHighlighted + " bg=" + bg + " border=" + bd + " thick=" + dlg.SuggestionsBox.BorderThickness.Left + " header=" + dlg.SuggestionsHeader.Text);

                bool fpLine = dlg.FingerprintDone && dlg.FingerprintText.Text.StartsWith("Binary fingerprint: Found symbol: ssbu_online_deluxe_set_render_config");
                bool sugBadges = dlg.SuggestionBadges.Count == dlg.DisplayedSuggestions.Count && dlg.SuggestionBadges.Count >= 1 && dlg.SuggestionBadges.All(b => b.Text.EndsWith("% match"));
                var topSug = dlg.DisplayedSuggestions.FirstOrDefault();
                bool topOk = topSug != null && topSug.Repo == "saad-script/ssbu-online-deluxe" && topSug.Confidence >= 88;
                check("11. LinkSourceDialog: async fingerprint status line ('Scanning binary fingerprint…' -> matched symbol) and '% match' confidence badges on every Suggested Source",
                    scanning && fpLine && sugBadges && topOk,
                    "scanning=" + scanning + " fp='" + dlg.FingerprintText.Text + "' badges=" + string.Join(",", dlg.SuggestionBadges.Select(b => b.Text).ToArray()) + " top=" + (topSug != null ? topSug.Repo + "@" + topSug.Confidence : "none"));

                bool ghBadges = dlg.GhBadges.Count == dlg.GhCandidates.Count && dlg.GhCandidates.Count == 3 && dlg.GhBadges.All(b => b.Text.EndsWith("% match"));
                bool ghSorted = dlg.GhCandidates.Count == 3 && dlg.GhCandidates[0].Confidence >= dlg.GhCandidates[1].Confidence && dlg.GhCandidates[1].Confidence >= dlg.GhCandidates[2].Confidence
                    && dlg.GhCandidates[2].FullName == "other/random-website-theme" && dlg.GhCandidates[0].FullName == "saad-script/ssbu-online-deluxe";
                bool ghShown = dlg.GhBadges.Count > 0 && dlg.GhBadges[0].Text == dlg.GhCandidates[0].Confidence + "% match";
                bool noSn0w = !dlg.GhCandidates.Any(c => c.FullName.ToLowerInvariant().Contains("sn0w"));
                check("12. LinkSourceDialog: '% match' confidence badges on every Live GitHub match, sorted highest confidence first, fingerprint-matched repo on top, SN0W fork absent",
                    ghBadges && ghSorted && ghShown && noSn0w,
                    "badges=" + string.Join(",", dlg.GhBadges.Select(b => b.Text).ToArray()) + " order=" + string.Join(",", dlg.GhCandidates.Select(c => c.FullName + "@" + c.Confidence).ToArray()));

                // Use button on the fingerprint suggestion fills the link box
                var useBtn = dlg.SuggestionsPanel.Children.OfType<Border>().Select(b => b.Child as DockPanel).Where(d => d != null).SelectMany(d => d.Children.OfType<Button>()).FirstOrDefault();
                if (useBtn != null) useBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool useOk = useBtn != null && dlg.LinkBox.Text == "saad-script/ssbu-online-deluxe";
                check("13. Use on the top (fingerprint) suggestion fills the link box with saad-script/ssbu-online-deluxe", useOk, "link=" + dlg.LinkBox.Text);
                try { dlg.Close(); } catch { }

                // no suggestions -> panel not green
                BinaryFingerprint.InspectHook = r => new FingerprintResult { Error = "Switch not connected" };
                var unk = new ComponentRow { Component = "Some Unknown Thing", CatalogId = "some-unknown-thing", Category = "Homebrew App", SwitchPath = "switch/SomeUnknownThing/SomeUnknownThing.nro" };
                var dlg2 = new LinkSourceDialog(null, unk, null, null);
                dlg2.AutoSearchEnabled = false;
                dlg2.WindowStartupLocation = WindowStartupLocation.Manual; dlg2.Left = -20000; dlg2.Top = -20000; dlg2.ShowInTaskbar = false; dlg2.ShowActivated = false;
                dlg2.Show();
                for (int i = 0; i < 60 && !dlg2.FingerprintDone; i++) { Pump(dlg2); Thread.Sleep(50); }
                Pump(dlg2);
                bool notGreen = dlg2.DisplayedSuggestions.Count == 0 && !dlg2.SuggestionsHighlighted && Hex(dlg2.SuggestionsBox.BorderBrush) != "#FF22C55E";
                bool kept = dlg2.LinkBox != null && dlg2.SaveBtn != null && dlg2.ResetBtn != null && dlg2.GhSearchBox != null && dlg2.ScopeBundle != null;
                check("14. Row without suggestions: panel stays neutral (not green); fingerprint unavailable message shown; paste/save/reset/search kept",
                    notGreen && kept && dlg2.FingerprintText.Text.Contains("not connected"),
                    "count=" + dlg2.DisplayedSuggestions.Count + " border=" + Hex(dlg2.SuggestionsBox.BorderBrush) + " fp='" + dlg2.FingerprintText.Text + "' kept=" + kept);

                // fingerprint adds a suggestion for a row with no catalog suggestion -> turns green
                dlg2.ApplyFingerprint(BinaryFingerprint.InspectBytes(BuildNro("\0https://github.com/SomeAuthor/SomeUnknownThing\0", "", "", "", false, 0), "x.nro"));
                Pump(dlg2);
                bool turnedGreen = dlg2.DisplayedSuggestions.Count == 1 && dlg2.DisplayedSuggestions[0].Repo == "SomeAuthor/SomeUnknownThing" && dlg2.SuggestionsHighlighted && Hex(dlg2.SuggestionsBox.BorderBrush) == "#FF22C55E"
                    && dlg2.SuggestionBadges.Count == 1 && dlg2.SuggestionBadges[0].Text.EndsWith("% match");
                check("15. Binary fingerprint suggestion for a row without catalog suggestions turns the Suggested Sources panel green with a confidence badge", turnedGreen,
                    "count=" + dlg2.DisplayedSuggestions.Count + " border=" + Hex(dlg2.SuggestionsBox.BorderBrush) + " badges=" + string.Join(",", dlg2.SuggestionBadges.Select(b => b.Text).ToArray()));
                try { dlg2.Close(); } catch { }
            }
            catch (Exception ex) { check("10-15. LinkSourceDialog UI", false, ex.ToString()); }
            finally { GitHubRepoSearch.FetchHook = null; BinaryFingerprint.InspectHook = null; BinaryFingerprint.FsProvider = null; }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "selftest_v1413.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }

    // Test double: an FtpFs whose reads come from a local folder.
    public class FileBackedFtpFs : FtpFs
    {
        readonly LocalSdFs inner;
        public int Reads = 0, RangeReads = 0;
        public FileBackedFtpFs(string root) : base("127.0.0.1", 1, null) { inner = new LocalSdFs(root); }
        public override byte[] ReadBytes(string rel, int maxBytes) { Reads++; return inner.ReadBytes(rel, maxBytes); }
        public override byte[] ReadRange(string rel, long offset, int count) { RangeReads++; return inner.ReadRange(rel, offset, count); }
    }
}
