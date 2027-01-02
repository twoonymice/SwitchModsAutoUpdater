// v1.4.13: binary fingerprinting for the Link Source dialog.
// Reads an unlinked Switch mod / Smash plugin binary (offline SD card or live Wi-Fi FTP, read-only, capped at ~6 MB)
// and looks for high-signal evidence of where it came from: embedded GitHub URLs, known exported symbols / crate
// signatures, and NRO/OVL asset (ASET) NACP title + author metadata.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public class FingerprintCandidate
    {
        public string Repo = "";
        public string Label = "";
        public string Note = "";
        public string Mode = "single";
        public string BundleId = "";
        public string MemberFile = "";
        public int Confidence = 0;
        public string Reason = "";
        public bool FromFingerprint = false;
    }

    public class FingerprintResult
    {
        public bool Ok = false;                 // bytes were read and inspected
        public string Error = "";
        public string Path = "";
        public string Source = "";              // "SD card" / "Wi-Fi FTP" / ""
        public int BytesScanned = 0;
        public long FileSize = 0;
        public bool IsNro = false;
        public string NacpTitle = "";
        public string NacpAuthor = "";
        public string NacpVersion = "";
        public List<string> EmbeddedRepos = new List<string>();
        public List<string> MatchedSymbols = new List<string>();
        public List<string> DetectedSignals = new List<string>();
        public List<FingerprintCandidate> CandidateSources = new List<FingerprintCandidate>();
        public List<string> SearchTokens = new List<string>();
        public string ImprovedSearchQuery = "";

        public string StatusLine
        {
            get
            {
                if (!Ok) return "Binary fingerprint: " + (Error.Length > 0 ? Error : "not available") + " — using name-based suggestions.";
                if (DetectedSignals.Count == 0) return "Binary fingerprint: no identifying strings found in " + (Path.Length > 0 ? Path.Substring(Path.LastIndexOf('/') + 1) : "the file") + ".";
                var top = CandidateSources.OrderByDescending(c => c.Confidence).FirstOrDefault();
                string s = "Binary fingerprint: " + string.Join("; ", DetectedSignals.Take(3).ToArray());
                if (top != null) s += " → " + top.Repo + " (" + top.Confidence + "% match)";
                return s;
            }
        }
    }

    public static class BinaryFingerprint
    {
        public const int MaxScanBytes = 6 * 1024 * 1024;
        public const int MaxAssetBytes = 512 * 1024;

        // Test hooks
        public static Func<ComponentRow, FingerprintResult> InspectHook = null;
        public static Func<ISwitchFs> FsProvider = null;       // set by MainWindow; null in tests -> no SD/FTP access
        public static string LastSourceKind = "";

        class Sig
        {
            public string[] Needles; public string SymbolLabel; public string Repo; public string Label; public string Note; public int Conf; public string Mode = "single"; public string BundleId = ""; public string Member = ""; public string Query = "";
        }

        static readonly Sig[] Sigs = new[]
        {
            new Sig { Needles = new[] { "ssbu_online_deluxe_set_render_config" }, SymbolLabel = "ssbu_online_deluxe_set_render_config", Repo = "saad-script/ssbu-online-deluxe", Label = "SSBU Online Deluxe (official upstream, saad-script)", Note = "Exports ssbu_online_deluxe_set_render_config — this file is built from SSBU Online Deluxe.", Conf = 92 },
            new Sig { Needles = new[] { "ssbu_online_deluxe", "ssbu-online-deluxe" }, SymbolLabel = "ssbu_online_deluxe", Repo = "saad-script/ssbu-online-deluxe", Label = "SSBU Online Deluxe (official upstream, saad-script)", Note = "Contains ssbu_online_deluxe identifiers — built from SSBU Online Deluxe.", Conf = 88 },
            new Sig { Needles = new[] { "libnx_over", "nx_over", "nx-over" }, SymbolLabel = "nx_over", Repo = "saad-script/ssbu-online-deluxe", Label = "SSBU Online Deluxe (official upstream, saad-script)", Note = "nx-over was bundled in SSBU Online Deluxe releases up to v1.4.3; v2.0.0 replaced it (libssbu_online_deluxe.nro).", Conf = 84, Mode = "bundle", BundleId = "ssbu-online-deluxe", Member = "libnx_over.nro", Query = "ssbu online deluxe" },
            new Sig { Needles = new[] { "smash_present", "smash-present", "libsmash_present" }, SymbolLabel = "smash_present", Repo = "", Query = "smash-present", Conf = 0 },
            new Sig { Needles = new[] { "moonydetect" }, SymbolLabel = "moonydetect", Repo = "twoonymice/MoonyDetect", Label = "MoonyDetect (twoonymice/MoonyDetect)", Conf = 90 },
            new Sig { Needles = new[] { "switch_updater_hud", "SwitchUpdater" }, SymbolLabel = "switch_updater_hud", Repo = "twoonymice/SwitchUpdaterOverlay", Label = "Switch Updater HUD (twoonymice/SwitchUpdaterOverlay)", Conf = 90 },
            new Sig { Needles = new[] { "arcropolis" }, SymbolLabel = "arcropolis", Repo = "Raytwo/ARCropolis", Label = "ARCropolis (Raytwo/ARCropolis)", Conf = 88 },
            new Sig { Needles = new[] { "training_modpack" }, SymbolLabel = "training_modpack", Repo = "jugeeya/UltimateTrainingModpack", Label = "Ultimate Training Modpack (jugeeya/UltimateTrainingModpack)", Conf = 88 },
            new Sig { Needles = new[] { "smashline" }, SymbolLabel = "smashline", Repo = "blu-dev/smashline", Label = "smashline (blu-dev/smashline)", Conf = 86 },
            new Sig { Needles = new[] { "imgui_smash", "imgui-smash" }, SymbolLabel = "imgui_smash", Repo = "Coolsonickirby/imgui-smash", Label = "imgui-smash (Coolsonickirby/imgui-smash)", Conf = 86 },
            new Sig { Needles = new[] { "ssbu_pia", "pia_manager", "ssbu-pia" }, SymbolLabel = "ssbu_pia_manager", Repo = "project-ultelier/ssbu-pia-interface", Label = "ssbu-pia-interface (project-ultelier/ssbu-pia-interface)", Conf = 84 },
            new Sig { Needles = new[] { "ultrahand" }, SymbolLabel = "ultrahand", Repo = "ppkantorski/Ultrahand-Overlay", Label = "Ultrahand Overlay (ppkantorski/Ultrahand-Overlay)", Conf = 86 },
        };

        // Generic toolchain / SDK / library repos that appear in many binaries and say nothing about the mod's source.
        static readonly string[] IgnoredRepos = new[]
        {
            "rust-lang/", "skyline-dev/skyline", "switchbrew/", "llvm/", "madler/zlib", "openssl/", "curl/", "bminor/", "libsdl-org/",
            "devkitpro/", "shim-", "seanmiddleditch/", "nothings/", "mackron/", "xiph/", "glennrp/", "tronkko/", "jarro2783/", "gabime/",
            "nlohmann/", "ocornut/", "nothings", "google/", "protocolbuffers/", "madler/", "zlib-ng/", "facebook/", "fmtlib/", "simdjson/",
            "microsoft/", "python/", "git/", "actions/", "nayuki/", "richgel999/", "nothings/stb", "nothings/single_file_libs"
        };

        public static bool IsIgnoredRepo(string fullName)
        {
            string f = (fullName ?? "").ToLowerInvariant();
            if (f.Length == 0) return true;
            if (GitHubRepoSearch.IsSn0wDeluxeFork(f)) return true;
            if (f.StartsWith("sn0w")) return true;
            foreach (var ig in IgnoredRepos) if (f.StartsWith(ig.ToLowerInvariant(), StringComparison.Ordinal)) return true;
            string repo = f.Contains("/") ? f.Substring(f.IndexOf('/') + 1) : f;
            if (repo == "rust" || repo == "cargo" || repo == "libc" || repo == "skyline" || repo == "libnx") return true;
            return false;
        }

        static string CStr(byte[] b, int off, int max)
        {
            if (b == null || off < 0 || off >= b.Length) return "";
            int end = Math.Min(b.Length, off + max);
            int i = off;
            while (i < end && b[i] != 0) i++;
            try { return Encoding.UTF8.GetString(b, off, i - off).Trim(); } catch { return ""; }
        }

        static uint U32(byte[] b, int o) { return (o + 4 <= b.Length) ? BitConverter.ToUInt32(b, o) : 0; }
        static ulong U64(byte[] b, int o) { return (o + 8 <= b.Length) ? BitConverter.ToUInt64(b, o) : 0; }

        // NRO/OVL: header magic "NRO0" at 0x10, total size at 0x18. Asset section ("ASET") follows the NRO image.
        public static bool TryGetAssetOffset(byte[] head, out long assetOffset)
        {
            assetOffset = -1;
            if (head == null || head.Length < 0x20) return false;
            if (head[0x10] != 'N' || head[0x11] != 'R' || head[0x12] != 'O' || head[0x13] != '0') return false;
            uint size = U32(head, 0x18);
            if (size < 0x80) return false;
            assetOffset = size;
            return true;
        }

        // Parses an ASET block (starting at the ASET magic). If the NACP lies outside 'aset' the caller can pass it separately.
        public static bool ParseAset(byte[] aset, byte[] nacpOverride, out string title, out string author, out string version, out long nacpRel, out long nacpSize)
        {
            title = author = version = ""; nacpRel = -1; nacpSize = 0;
            if (aset == null || aset.Length < 0x38) return false;
            if (aset[0] != 'A' || aset[1] != 'S' || aset[2] != 'E' || aset[3] != 'T') return false;
            nacpRel = (long)U64(aset, 0x18);
            nacpSize = (long)U64(aset, 0x20);
            byte[] n = null; int baseOff = 0;
            if (nacpRel >= 0 && nacpRel + 0x306 <= aset.Length && (nacpSize == 0 || nacpRel + nacpSize <= aset.Length + 0x1000)) { n = aset; baseOff = (int)nacpRel; }
            else if (nacpOverride != null) { n = nacpOverride; baseOff = 0; }
            if (n == null || baseOff + 0x300 > n.Length) return false;
            for (int lang = 0; lang < 16; lang++)
            {
                int e = baseOff + lang * 0x300;
                if (e + 0x300 > n.Length) break;
                string t = CStr(n, e, 0x200);
                string a = CStr(n, e + 0x200, 0x100);
                if (t.Length > 0 && title.Length == 0) { title = t; author = a; }
                if (title.Length > 0) break;
            }
            if (title.Length == 0)
            {
                // some homebrew only fill later languages
                for (int lang = 0; lang < 16 && title.Length == 0; lang++)
                {
                    int e = baseOff + lang * 0x300;
                    if (e + 0x300 > n.Length) break;
                    title = CStr(n, e, 0x200); author = CStr(n, e + 0x200, 0x100);
                }
            }
            version = CStr(n, baseOff + 0x3060, 0x10);
            return title.Length > 0 || author.Length > 0;
        }

        static string AsciiOf(byte[] b)
        {
            // Latin-1 keeps byte values so offsets stay stable; non-printables become separators.
            var sb = new StringBuilder(b.Length);
            for (int i = 0; i < b.Length; i++)
            {
                byte c = b[i];
                sb.Append(c >= 0x20 && c < 0x7F ? (char)c : '\n');
            }
            return sb.ToString();
        }

        static void AddCandidate(FingerprintResult r, string repo, string label, string note, int conf, string reason, string mode, string bundleId, string member)
        {
            if (string.IsNullOrEmpty(repo) || IsIgnoredRepo(repo)) return;
            var ex = r.CandidateSources.FirstOrDefault(c => c.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase));
            if (ex != null)
            {
                if (conf > ex.Confidence) { ex.Confidence = conf; ex.Reason = reason; }
                else if (reason.Length > 0 && !ex.Reason.Contains(reason)) ex.Reason += "; " + reason;
                return;
            }
            r.CandidateSources.Add(new FingerprintCandidate { Repo = repo, Label = label.Length > 0 ? label : repo, Note = note, Confidence = Math.Max(0, Math.Min(100, conf)), Reason = reason, Mode = mode, BundleId = bundleId, MemberFile = member, FromFingerprint = true });
        }

        // Inspects raw bytes (first ~6 MB of the file, plus an optional ASET/NACP block read separately from the end).
        public static FingerprintResult InspectBytes(byte[] data, string fileName, byte[] assetBlock = null)
        {
            var r = new FingerprintResult { Path = fileName ?? "" };
            if (data == null || data.Length == 0) { r.Error = "could not read the file"; return r; }
            r.Ok = true;
            r.BytesScanned = data.Length;
            string text = AsciiOf(data);
            string textLower = text.ToLowerInvariant();

            // 1. NRO header + ASET / NACP metadata
            long assetOff;
            byte[] aset = assetBlock;
            if (TryGetAssetOffset(data, out assetOff))
            {
                r.IsNro = true;
                if (aset == null && assetOff + 0x38 <= data.Length)
                {
                    aset = new byte[data.Length - assetOff];
                    Array.Copy(data, assetOff, aset, 0, aset.Length);
                }
            }
            if (aset != null)
            {
                string t, a, v; long nr, ns;
                if (ParseAset(aset, null, out t, out a, out v, out nr, out ns))
                {
                    r.NacpTitle = t; r.NacpAuthor = a; r.NacpVersion = v;
                    if (t.Length > 0) r.DetectedSignals.Add("Found NACP title: " + t + (v.Length > 0 ? " " + v : ""));
                    if (a.Length > 0) r.DetectedSignals.Add("Found NACP author: " + a);
                }
            }

            // 2. Embedded GitHub URLs
            foreach (Match m in Regex.Matches(text, @"github\.com/([A-Za-z0-9][A-Za-z0-9\-_.]{0,60})/([A-Za-z0-9\-_.]{1,100})", RegexOptions.IgnoreCase))
            {
                string owner = m.Groups[1].Value;
                string repo = m.Groups[2].Value.TrimEnd('.');
                if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo.Substring(0, repo.Length - 4);
                repo = repo.TrimEnd('.');
                if (repo.Length == 0) continue;
                string full = owner + "/" + repo;
                if (IsIgnoredRepo(full)) continue;
                if (!r.EmbeddedRepos.Contains(full, StringComparer.OrdinalIgnoreCase)) r.EmbeddedRepos.Add(full);
            }
            foreach (var full in r.EmbeddedRepos)
            {
                r.DetectedSignals.Add("Found embedded URL: github.com/" + full);
                AddCandidate(r, full, full, "Embedded in the binary: github.com/" + full, 96, "embedded github.com/" + full + " URL", "single", "", "");
            }

            // 3. Known symbols / crate signatures
            string improved = "";
            foreach (var s in Sigs)
            {
                string hit = null;
                foreach (var n in s.Needles)
                {
                    if (textLower.Contains(n.ToLowerInvariant())) { hit = n; break; }
                }
                if (hit == null) continue;
                // prefer the most specific label when the specific needle matched
                string shown = s.SymbolLabel;
                if (s.SymbolLabel == "ssbu_online_deluxe_set_render_config") shown = hit;
                r.MatchedSymbols.Add(shown);
                if (s.Repo.Length == 0)
                {
                    r.DetectedSignals.Add("Found symbol: " + shown);
                    if (improved.Length == 0 && s.Query.Length > 0) improved = s.Query;
                    if (!r.SearchTokens.Contains("smash-present")) r.SearchTokens.Add("smash-present");
                    continue;
                }
                r.DetectedSignals.Add("Found symbol: " + shown);
                AddCandidate(r, s.Repo, s.Label, s.Note, s.Conf, "internal symbol " + shown, s.Mode, s.BundleId, s.Member);
                if (!r.SearchTokens.Contains(s.Repo.Substring(s.Repo.IndexOf('/') + 1))) r.SearchTokens.Add(s.Repo.Substring(s.Repo.IndexOf('/') + 1));
                if (improved.Length == 0 && s.Query.Length > 0 && s.Repo.Length == 0) improved = s.Query;
            }

            // ssbu_online_deluxe generic + specific both matched: report the specific symbol first
            if (r.MatchedSymbols.Contains("ssbu_online_deluxe_set_render_config"))
            {
                r.MatchedSymbols.Remove("ssbu_online_deluxe");
                r.DetectedSignals.Remove("Found symbol: ssbu_online_deluxe");
            }

            foreach (var full in r.EmbeddedRepos) { string rn = full.Substring(full.IndexOf('/') + 1); if (!r.SearchTokens.Contains(rn)) r.SearchTokens.Add(rn); }

            // 4. Improved search query
            if (improved.Length > 0) r.ImprovedSearchQuery = improved;
            else if (r.EmbeddedRepos.Count > 0) r.ImprovedSearchQuery = r.EmbeddedRepos[0].Substring(r.EmbeddedRepos[0].IndexOf('/') + 1).Replace('_', ' ').Replace('-', ' ');
            else if (r.CandidateSources.Count > 0) { var top = r.CandidateSources.OrderByDescending(c => c.Confidence).First(); r.ImprovedSearchQuery = top.Repo.Substring(top.Repo.IndexOf('/') + 1).Replace('_', ' ').Replace('-', ' '); }
            else if (r.NacpTitle.Length > 0 && !LooksGenericTitle(r.NacpTitle, fileName)) r.ImprovedSearchQuery = GitHubRepoSearch.NormalizeQuery(CleanTitle(r.NacpTitle));

            if (r.NacpTitle.Length > 0) { string ct = CleanTitle(r.NacpTitle); if (ct.Length > 0 && !r.SearchTokens.Contains(ct)) r.SearchTokens.Add(ct); }
            if (r.NacpAuthor.Length > 0 && !r.SearchTokens.Contains(r.NacpAuthor)) r.SearchTokens.Add(r.NacpAuthor);

            // NACP title/author: nudge matching candidates slightly
            if (r.NacpTitle.Length > 0)
            {
                var tt = Tokens(r.NacpTitle);
                foreach (var c in r.CandidateSources)
                    if (tt.Any(x => x.Length >= 4 && c.Repo.ToLowerInvariant().Replace("-", "").Replace("_", "").Contains(x))) c.Confidence = Math.Min(98, c.Confidence + 2);
            }

            r.CandidateSources = r.CandidateSources.OrderByDescending(c => c.Confidence).ToList();
            return r;
        }

        static bool LooksGenericTitle(string title, string fileName)
        {
            string t = (title ?? "").Trim().ToLowerInvariant();
            return t.Length < 3 || t == "homebrew" || t == "application" || t == "nro";
        }

        public static string CleanTitle(string t)
        {
            string s = Regex.Replace(t ?? "", @"[^\w\s\-\.]", " ");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        public static List<string> Tokens(string s)
        {
            var list = new List<string>();
            foreach (var w in Regex.Split((s ?? "").ToLowerInvariant(), @"[^a-z0-9]+"))
            {
                string x = w;
                if (x.Length > 5 && x.StartsWith("lib")) x = x.Substring(3);
                if (x.Length < 2) continue;
                if (x == "switch" || x == "the" || x == "for" || x == "mod" || x == "nro" || x == "ovl" || x == "plugin" || x == "sysmodule") continue;
                if (!list.Contains(x)) list.Add(x);
            }
            return list;
        }

        // Relative SD path of the binary for a row ("" if it cannot be determined).
        public static string BinaryPathForRow(ComponentRow r)
        {
            if (r == null) return "";
            foreach (var part in (r.SwitchPath ?? "").Split(','))
            {
                string p = part.Trim();
                int par = p.IndexOf(" (", StringComparison.Ordinal);
                if (par > 0) p = p.Substring(0, par);
                p = p.Replace('\\', '/').Trim('/');
                if (p.Length == 0) continue;
                string f = p.Substring(p.LastIndexOf('/') + 1).ToLowerInvariant();
                if (f.EndsWith(".nro") || f.EndsWith(".ovl") || f.EndsWith(".nsp") || f.EndsWith(".kip") || f == "subsdk9" || f == "main" || f.EndsWith(".bin")) return p;
            }
            // fall back: first path with an extension
            foreach (var part in (r.SwitchPath ?? "").Split(','))
            {
                string p = part.Trim();
                int par = p.IndexOf(" (", StringComparison.Ordinal);
                if (par > 0) p = p.Substring(0, par);
                p = p.Replace('\\', '/').Trim('/');
                string f = p.Substring(p.LastIndexOf('/') + 1);
                if (f.Contains(".")) return p;
            }
            return "";
        }

        // Reads (read-only) from SD or FTP and inspects. Never throws.
        public static FingerprintResult InspectFs(ISwitchFs fs, string rel)
        {
            var r = new FingerprintResult { Path = rel ?? "" };
            if (fs == null) { r.Error = "Switch not connected"; return r; }
            if (string.IsNullOrEmpty(rel)) { r.Error = "no binary file detected for this row"; return r; }
            try
            {
                byte[] data = fs.ReadBytes(rel, MaxScanBytes);
                if (data == null || data.Length == 0) { r.Error = "could not read " + rel; return r; }
                byte[] asset = null;
                long off;
                if (TryGetAssetOffset(data, out off) && off + 0x38 > data.Length)
                {
                    // big file: the ASET block sits past the scan cap -> read just the asset header + NACP
                    byte[] hdr = fs.ReadRange(rel, off, 0x38);
                    if (hdr != null && hdr.Length >= 0x38 && hdr[0] == 'A' && hdr[1] == 'S' && hdr[2] == 'E' && hdr[3] == 'T')
                    {
                        long nrel = (long)U64(hdr, 0x18), nsize = (long)U64(hdr, 0x20);
                        long want = Math.Min(MaxAssetBytes, Math.Max(0x38, nrel + Math.Max(nsize, 0x4000)));
                        asset = fs.ReadRange(rel, off, (int)want);
                    }
                }
                r = InspectBytes(data, rel, asset);
                r.Source = fs is FtpFs ? "Wi-Fi FTP" : fs is RemoteUsbFsV210 ? fs.Describe() : "SD card";
                return r;
            }
            catch (Exception ex) { r.Error = "could not inspect " + rel + " (" + ex.GetType().Name + ")"; return r; }
        }

        public static FingerprintResult InspectRow(ComponentRow row)
        {
            if (InspectHook != null) return InspectHook(row);
            if (FsProvider == null) { return new FingerprintResult { Error = "Switch not connected" }; }
            ISwitchFs fs = null;
            try { fs = FsProvider(); } catch { fs = null; }
            return InspectFs(fs, BinaryPathForRow(row));
        }

        // ---------------- merging with catalog suggestions ----------------
        public static int CatalogConfidence(SourceSuggestion s, int index, FingerprintResult fp)
        {
            int c = index == 0 ? 76 : Math.Max(55, 70 - index * 5);
            if (fp != null && fp.Ok)
            {
                var f = fp.CandidateSources.FirstOrDefault(x => x.Repo.Equals(s.Repo, StringComparison.OrdinalIgnoreCase));
                if (f != null) c = Math.Max(c, Math.Min(98, f.Confidence + 3));   // catalog + binary agree
            }
            return c;
        }

        public static List<FingerprintCandidate> MergeSuggestions(List<SourceSuggestion> catalog, FingerprintResult fp)
        {
            var list = new List<FingerprintCandidate>();
            if (fp != null && fp.Ok)
                foreach (var c in fp.CandidateSources)
                    list.Add(new FingerprintCandidate { Repo = c.Repo, Label = c.Label, Note = c.Note, Mode = c.Mode, BundleId = c.BundleId, MemberFile = c.MemberFile, Confidence = c.Confidence, Reason = "Binary fingerprint: " + c.Reason, FromFingerprint = true });
            if (catalog != null)
            {
                for (int i = 0; i < catalog.Count; i++)
                {
                    var s = catalog[i];
                    if (IsIgnoredRepo(s.Repo)) continue;
                    int conf = CatalogConfidence(s, i, fp);
                    var ex = list.FirstOrDefault(x => x.Repo.Equals(s.Repo, StringComparison.OrdinalIgnoreCase));
                    if (ex != null)
                    {
                        ex.Label = s.Label; if (s.Note.Length > 0) ex.Note = s.Note;
                        ex.Mode = s.Mode; ex.BundleId = s.BundleId; ex.MemberFile = s.MemberFile;
                        ex.Confidence = Math.Max(ex.Confidence, conf);
                        ex.Reason += "; catalog suggestion";
                        continue;
                    }
                    list.Add(new FingerprintCandidate { Repo = s.Repo, Label = s.Label, Note = s.Note, Mode = s.Mode, BundleId = s.BundleId, MemberFile = s.MemberFile, Confidence = conf, Reason = "Catalog suggestion (name / filename)", FromFingerprint = false });
                }
            }
            return list.OrderByDescending(x => x.Confidence).ToList();
        }
    }

    // v1.4.13: confidence scoring for live GitHub matches in Link Source.
    public static class GitHubCandidateScore
    {
        public static int ScoreCandidate(GhRepoCandidate c, string modName, string fileName, FingerprintResult fp)
        {
            if (c == null) return 0;
            var want = new List<string>();
            foreach (var t in BinaryFingerprint.Tokens(modName)) if (!want.Contains(t)) want.Add(t);
            foreach (var t in BinaryFingerprint.Tokens(Path.GetFileName((fileName ?? "").Replace('\\', '/')))) if (!want.Contains(t)) want.Add(t);
            string repoFull = (c.FullName ?? "").ToLowerInvariant();
            string repoName = repoFull.Contains("/") ? repoFull.Substring(repoFull.IndexOf('/') + 1) : repoFull;
            string owner = repoFull.Contains("/") ? repoFull.Substring(0, repoFull.IndexOf('/')) : "";
            string repoFlat = Regex.Replace(repoName, @"[^a-z0-9]", "");
            string desc = (c.Description ?? "").ToLowerInvariant();
            var repoTokens = BinaryFingerprint.Tokens(repoName);

            double score = 20;
            if (want.Count > 0)
            {
                int inName = want.Count(t => repoFlat.Contains(t));
                int inDesc = want.Count(t => desc.Contains(t));
                score += 45.0 * inName / want.Count;
                score += 12.0 * inDesc / want.Count;
                string wantFlat = string.Concat(want.ToArray());
                if (repoFlat == wantFlat) score += 15;
                // extra unrelated words in the repo name lower the score a bit
                int extra = repoTokens.Count(t => !want.Any(w => t.Contains(w) || w.Contains(t)));
                score -= Math.Min(12, extra * 4);
            }
            // binary fingerprint evidence
            if (fp != null && fp.Ok)
            {
                var fpc = fp.CandidateSources.FirstOrDefault(x => x.Repo.Equals(c.FullName, StringComparison.OrdinalIgnoreCase));
                if (fpc != null) score = Math.Max(score + 30, fpc.Confidence - 2);   // binary evidence outweighs a filename-only name match
                else if (fp.EmbeddedRepos.Any(x => x.Equals(c.FullName, StringComparison.OrdinalIgnoreCase))) score = Math.Max(score + 30, 94);
                else
                {
                    foreach (var tok in fp.SearchTokens)
                        foreach (var t in BinaryFingerprint.Tokens(tok))
                            if (t.Length >= 4 && (repoFlat.Contains(t) || desc.Contains(t))) { score += 8; goto doneFp; }
                    if (fp.NacpAuthor.Length > 0 && owner.Length > 0 && Regex.Replace(fp.NacpAuthor.ToLowerInvariant(), @"[^a-z0-9]", "").Contains(owner)) score += 8;
                }
                doneFp: ;
            }
            // Switch / Smash relevance (v2.2.26: word-boundary smash check + non-Switch conference/slides penalty)
            string all = repoFull + " " + desc;
            bool switchRelevant = all.Contains("switch") || all.Contains("ssbu") || all.Contains("skyline") || all.Contains("arcropolis") || all.Contains("smashline") || all.Contains("nro") || all.Contains("homebrew") || all.Contains("atmosphere") || all.Contains("nx-") || all.Contains("libnx") || all.Contains("sysmodule") || all.Contains("overlay") || all.Contains("horizon") || Regex.IsMatch(all, @"\bsmash(?:bros|ult)?\b", RegexOptions.IgnoreCase);
            if (switchRelevant) score += 6;
            else if (Regex.IsMatch(all, @"\b(smashingconf|conference|slides|presentation|keynote|wordpress|website|portfolio|resume)\b", RegexOptions.IgnoreCase)) score -= 45;
            else if (fp == null || !fp.Ok) score -= 18;
            // popularity (small)
            if (c.Stars > 0) score += Math.Min(6, Math.Log10(c.Stars + 1) * 2.2);
            if (c.Archived) score -= 8;
            if (c.Fork) score -= 6;
            if (GitHubRepoSearch.IsSn0wDeluxeFork(c.FullName)) return 0;
            return (int)Math.Round(Math.Max(1, Math.Min(99, score)));
        }

        public static List<GhRepoCandidate> Rank(List<GhRepoCandidate> items, string modName, string fileName, FingerprintResult fp)
        {
            var list = (items ?? new List<GhRepoCandidate>()).Where(c => !GitHubRepoSearch.IsSn0wDeluxeFork(c.FullName)).ToList();
            foreach (var c in list) c.Confidence = ScoreCandidate(c, modName, fileName, fp);
            return list.OrderByDescending(c => c.Confidence).ThenByDescending(c => c.Stars).ToList();
        }
    }
}
