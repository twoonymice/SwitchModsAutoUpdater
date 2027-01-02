// v2.2.18 (Eric): identify and remember the specific GameBanana upload and archive subfolder for each installed mod.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchAutoUpdater
{
    public sealed class UploadLinkV2218
    {
        public string ModId = "", FileId = "", FileName = "", Subfolder = "", Status = "", Md5 = "";
        public bool Manual;
        public bool CheckedV2225;
        public List<string> Files = new List<string>();
        public bool Resolved { get { return Status == "matched"; } }
        public bool Ambiguous { get { return Status == "ambiguous" || Status == "unmatched" || Status == "mismatch"; } }
        public bool LegacyUnresolvedV2225 { get { return !Manual && !CheckedV2225 && (Status == "ambiguous" || Status == "unmatched"); } }
        public bool ShowWarningV2225 { get { return !LegacyUnresolvedV2225 && (Status == "ambiguous" || Status == "mismatch"); } }

        public string Encode()
        {
            var lines = new List<string>();
            string[] vals = { ModId, FileId, FileName, Subfolder, Status, Md5, Manual ? "1" : "0" };
            foreach (var v in vals) lines.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(v ?? "")));
            string snap = string.Join("\n", (Files ?? new List<string>()).Take(300).ToArray());
            lines.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(snap)));
            if (CheckedV2225 && Ambiguous) lines.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes("2.2.25")));
            return string.Join(".", lines.ToArray());
        }

        public UploadLinkV2218 Clone() { return Decode(Encode()); }

        public static UploadLinkV2218 Decode(string s)
        {
            try
            {
                if (string.IsNullOrEmpty(s)) return null;
                var p = s.Split('.');
                if (p.Length < 8) return null;
                var v = p.Select(x => Encoding.UTF8.GetString(Convert.FromBase64String(x))).ToArray();
                return new UploadLinkV2218
                {
                    ModId = v[0], FileId = v[1], FileName = v[2], Subfolder = v[3], Status = v[4], Md5 = v[5], Manual = v[6] == "1",
                    CheckedV2225 = v.Length > 8 && v[8] == "2.2.25",
                    Files = v[7].Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList()
                };
            }
            catch { return null; }
        }

        public static string Json(string jsonTarget, UploadLinkV2218 u)
        {
            if (u == null) return "";
            Func<string, string> E = GameBananaClient.JsonEscape;
            return ", \"upload_id\": \"" + E(u.FileId) + "\", \"upload_name\": \"" + E(u.FileName)
                + "\", \"upload_subfolder\": \"" + E(u.Subfolder) + "\", \"upload_status\": \"" + E(u.Status)
                + "\", \"upload_link_data\": \"" + u.Encode() + "\"";
        }

        public static UploadLinkV2218 ReadJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var u = Decode(GameBananaClient.JsonStr(json, "upload_link_data"));
            return u;
        }
    }

    public static partial class UploadMatchV2218
    {
        public sealed class Upload
        {
            public string Id = "", Name = "", Url = "", Description = "", Md5 = "";
            public long Size;
            public List<DeepFileMatchV2211.ArcEntry> Entries = new List<DeepFileMatchV2211.ArcEntry>();
            public GbFileInfo File;
        }

        public sealed class Option
        {
            public Upload Upload;
            public string Subfolder = "";
            public Dictionary<string, DeepFileMatchV2211.ArcEntry> Files = new Dictionary<string, DeepFileMatchV2211.ArcEntry>(StringComparer.OrdinalIgnoreCase);
            public double Score;
            public double FileScore;
            public string Label(string pageName)
            {
                return Display(pageName, Upload.Name, Upload.Description, Subfolder, Upload.File != null ? "" : "");
            }
        }

        public sealed class Source
        {
            public string Folder = "";
            public Dictionary<string, long> Files = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            public Func<string, uint?> Crc;
            public bool HasTreesOnlyMetadata;
        }

        public sealed class Result
        {
            public UploadLinkV2218 Link;
            public List<Option> Options = new List<Option>();
            public Option Best;
            public List<Option> Ties = new List<Option>();
        }

        public static Func<string, List<Upload>> UploadsHookForTest;
        public static Func<string, Source> SourceHookForTest;
        public static Func<Upload, List<DeepFileMatchV2211.ArcEntry>> HeaderHookForTest;

        static readonly object gate = new object();
        static readonly Dictionary<string, List<DeepFileMatchV2211.ArcEntry>> listCache = new Dictionary<string, List<DeepFileMatchV2211.ArcEntry>>();
        static readonly Dictionary<string, Result> results = new Dictionary<string, Result>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Source> sources = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, UploadLinkV2218> pending = new Dictionary<string, UploadLinkV2218>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Roots = new HashSet<string>(new[] { "ui", "fighter", "stage", "sound", "effect", "camera", "stream;", "prebuilt;", "assist", "item", "spirits", "param", "skyline" }, StringComparer.OrdinalIgnoreCase);

        public static string Key(string folder, string id) { return (folder ?? "") + "\n" + (id ?? ""); }

        public static string FileId(GbFileInfo f)
        {
            if (f == null) return "";
            if (!string.IsNullOrEmpty(f.FileId)) return f.FileId;
            var m = Regex.Match(f.DownloadUrl ?? "", "/dl/([0-9]+)");
            return m.Success ? m.Groups[1].Value : "";
        }

        static string Clean(string p) { return (p ?? "").Replace('\\', '/').Trim().TrimStart('/'); }
        static string Leaf(string p) { p = Clean(p); return p.Substring(p.LastIndexOf('/') + 1).ToLowerInvariant(); }
        static bool Meta(string p)
        {
            string f = Leaf(p);
            return f.Length == 0 || f == "info.toml" || f == "config.json" || f == "config.ini" || f == ".ds_store" || f == "desktop.ini"
                || f == "thumbs.db" || f.StartsWith("._") || f.StartsWith("readme") || (f.StartsWith("preview.") && !f.EndsWith(".nro"));
        }

        static string Prefix(string path, out string rel)
        {
            string p = Clean(path);
            var parts = p.Split('/');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (Roots.Contains(parts[i]))
                {
                    rel = string.Join("/", parts.Skip(i).ToArray()).ToLowerInvariant();
                    return i == 0 ? "" : string.Join("/", parts.Take(i).ToArray()) + "/";
                }
            }
            rel = p.ToLowerInvariant();
            return null;
        }

        public static Dictionary<string, long> LocalSet(IEnumerable<KeyValuePair<string, long>> files, Dictionary<string, string> originals)
        {
            var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (files == null) return d;
            foreach (var kv in files)
            {
                if (Meta(kv.Key)) continue;
                string rel;
                string pre = Prefix(kv.Key, out rel);
                if (pre == null) rel = Leaf(kv.Key);
                if (!d.ContainsKey(rel)) d[rel] = kv.Value;
                if (originals != null && !originals.ContainsKey(rel)) originals[rel] = kv.Key;
            }
            return d;
        }

        public static List<Option> Split(Upload u)
        {
            var groups = new Dictionary<string, Option>(StringComparer.OrdinalIgnoreCase);
            var entries = (u.Entries ?? new List<DeepFileMatchV2211.ArcEntry>()).Where(e => e != null && !string.IsNullOrEmpty(e.Path)).ToList();
            // Reuse the 2.2.11 archive variant split; keep only the individual mod roots, not the combined parent folders.
            var split = DeepFileMatchV2211.SplitVariantFolders(entries);
            foreach (var e in entries)
            {
                if (Meta(e.Path) || Clean(e.Path).StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)) continue;
                string rel;
                string pre = Prefix(e.Path, out rel);
                if (pre == null) continue;
                Option o;
                if (!groups.TryGetValue(pre, out o))
                {
                    o = new Option { Upload = u, Subfolder = pre };
                    groups[pre] = o;
                }
                Dictionary<string, DeepFileMatchV2211.ArcEntry> variant;
                DeepFileMatchV2211.ArcEntry found;
                if (split.TryGetValue(pre.ToLowerInvariant(), out variant) && variant.TryGetValue(rel, out found)) eCrc(o, rel, found);
                else eCrc(o, rel, e);
            }
            if (groups.Count == 0)
            {
                // Plugins and other uploads without Smash content folders.
                var useful = entries.Where(e => !Meta(e.Path)).ToList();
                var o = new Option { Upload = u };
                foreach (var e in useful)
                {
                    string n = Leaf(e.Path);
                    if (!o.Files.ContainsKey(n)) o.Files[n] = e;
                }
                if (useful.Count > 0)
                {
                    var dirs = useful.Select(e => { string p = Clean(e.Path); int i = p.LastIndexOf('/'); return i < 0 ? "" : p.Substring(0, i + 1); }).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    if (dirs.Count == 1) o.Subfolder = dirs[0];
                    else
                    {
                        // Several plugin variants in separate folders are separate choices.
                        var separate = new List<Option>();
                        bool allSameLeaves = dirs.Count > 1 && useful.Select(e => Leaf(e.Path)).Distinct(StringComparer.OrdinalIgnoreCase).Count() < useful.Count;
                        if (allSameLeaves)
                        {
                            foreach (var dir in dirs)
                            {
                                var x = new Option { Upload = u, Subfolder = dir };
                                foreach (var e in useful)
                                {
                                    string p = Clean(e.Path);
                                    int i = p.LastIndexOf('/');
                                    string d = i < 0 ? "" : p.Substring(0, i + 1);
                                    if (string.Equals(d, dir, StringComparison.OrdinalIgnoreCase)) x.Files[Leaf(e.Path)] = e;
                                }
                                separate.Add(x);
                            }
                            return separate;
                        }
                    }
                }
                groups[o.Subfolder] = o;
            }
            return groups.Values.ToList();
        }

        static void eCrc(Option o, string rel, DeepFileMatchV2211.ArcEntry e)
        {
            DeepFileMatchV2211.ArcEntry old;
            if (!o.Files.TryGetValue(rel, out old) || (!old.HasCrc && e.HasCrc)) o.Files[rel] = e;
        }

        static string Singular(string w)
        {
            if (w == "sfx") return "sound";
            if (w == "effects" || w == "fx" || w == "vfx") return "effect";
            if (w == "voices") return "voice";
            if (w == "sounds") return "sound";
            if (w == "css" || w == "icons" || w == "icon" || w == "portraits" || w == "portrait") return "ui";
            return w;
        }

        static HashSet<string> Tokens(string s)
        {
            s = s ?? "";
            s = Regex.Replace(s, "[.](zip|rar|7z)$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, "([a-z])([A-Z])", "$1 $2");
            var h = new HashSet<string>();
            foreach (var raw in Regex.Split(s.ToLowerInvariant(), "[^a-z0-9]+"))
                if (raw.Length > 0) h.Add(Singular(raw));
            return h;
        }

        static HashSet<string> OptionTokens(Option o)
        {
            var t = Tokens(o.Upload.Name);
            foreach (var x in Tokens(o.Upload.Description)) t.Add(x);
            foreach (var x in Tokens(o.Subfolder)) t.Add(x);
            return t;
        }

        static double NameSim(string a, string b)
        {
            var x = Tokens(a); var y = Tokens(b);
            if (x.Count == 0 || y.Count == 0) return 0;
            return (double)x.Count(y.Contains) / x.Union(y).Count();
        }

        static double CompareFiles(Dictionary<string, long> local, Option o, bool slotless)
        {
            if (local.Count == 0 || o.Files.Count == 0) return 0;
            Dictionary<string, DeepFileMatchV2211.ArcEntry> other = o.Files;
            Dictionary<string, long> mine = local;
            if (slotless)
            {
                other = new Dictionary<string, DeepFileMatchV2211.ArcEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in o.Files) { string k = SkinFileMatchV226.Slotless(kv.Key); if (!other.ContainsKey(k)) other[k] = kv.Value; }
                mine = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in local) mine[SkinFileMatchV226.Slotless(kv.Key)] = kv.Value;
            }
            double hit = 0;
            int known = 0;
            foreach (var kv in mine)
            {
                DeepFileMatchV2211.ArcEntry e;
                if (!other.TryGetValue(kv.Key, out e)) continue;
                hit++;
                if (kv.Value >= 0 && e.Size >= 0)
                {
                    known++;
                    if (kv.Value != e.Size) hit -= 0.35;
                }
            }
            if (hit == 0 && !mine.Keys.Any(other.ContainsKey)) return 0;
            double recall = Math.Max(0, hit) / mine.Count;
            double precision = Math.Max(0, hit) / other.Count;
            // Coverage of the installed folder is primary; precision distinguishes a partial add-on from the full pack.
            double score = 0.72 * recall + 0.28 * precision;
            return slotless ? score * 0.92 : score;
        }

        // v2.2.18: a c05-only upload must not be linked to an installed c01 folder just because slotless paths look alike.
        static void DemoteOtherSlotUploadsV2218(Dictionary<string, long> local, List<Option> options)
        {
            if (local == null || options == null || local.Count == 0) return;
            var localSlots = SlotsOf(local.Keys);
            if (localSlots.Count != 1) return;
            string want = localSlots.First();
            foreach (var o in options)
            {
                if (o == null || o.Files == null || o.Files.Count == 0) continue;
                var slots = SlotsOf(o.Files.Keys);
                if (slots.Count == 0 || slots.Contains(want)) continue;
                o.Score -= 1.0;
                o.FileScore = 0;
            }
        }

        static HashSet<string> SlotsOf(IEnumerable<string> paths)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                var m = Regex.Match(p.Replace('\\', '/'), @"(?:^|/)(c\d\d)(?:/|$)|_(\d\d)\.bntx$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                string slot = m.Groups[1].Success ? m.Groups[1].Value : "c" + m.Groups[2].Value;
                set.Add(slot.ToLowerInvariant());
            }
            return set;
        }

        public static Result Match(Source src, List<Upload> uploads, string pageName, bool network, UploadLinkV2218 previous)
        {
            var res = new Result();
            src = src ?? new Source();
            uploads = uploads ?? new List<Upload>();
            string modId = previous != null ? previous.ModId : "";
            foreach (var u in uploads) if (u != null) res.Options.AddRange(Split(u));
            if (res.Options.Count == 0)
            {
                res.Link = new UploadLinkV2218 { ModId = modId, Status = "unmatched" };
                return res;
            }

            var local = src.Files ?? new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (local.Count == 0 && previous != null && previous.Files != null && previous.Files.Count > 0)
            {
                local = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in previous.Files) local[f] = -1;
            }

            var folderTokens = Tokens(src.Folder);
            if (previous != null)
            {
                string oldSub = previous.Subfolder ?? "";
                if (folderTokens.Count == 0) folderTokens = Tokens(previous.FileName + "/" + oldSub);
            }
            var tok = res.Options.Select(OptionTokens).ToList();
            var all = new HashSet<string>(tok.SelectMany(t => t));
            var common = new HashSet<string>(all);
            foreach (var t in tok) common.IntersectWith(t);
            var distinctive = new HashSet<string>(all.Where(t => !common.Contains(t)));

            // A replacement is compared with the previous upload's distinctive name as well as the installed folder.
            var previousTokens = new HashSet<string>();
            if (previous != null)
            {
                previousTokens = Tokens(previous.FileName);
                foreach (var t in Tokens(previous.Subfolder)) previousTokens.Add(t);
                foreach (var t in Tokens(pageName ?? "")) previousTokens.Remove(t);
            }

            for (int i = 0; i < res.Options.Count; i++)
            {
                var o = res.Options[i];
                double exact = CompareFiles(local, o, false);
                double loose = exact < 0.6 && local.Count > 0 ? CompareFiles(local, o, true) : 0;
                o.FileScore = Math.Max(exact, loose);
            }

            bool anyFiles = local.Count > 0 && res.Options.Any(o => o.FileScore > 0);

            // CRC32 is consulted only when file lists leave several plausible choices, or to distinguish color variants.
            var plausible = res.Options.OrderByDescending(o => o.FileScore).ToList();
            double topFile = plausible[0].FileScore;
            var close = plausible.Where(o => o.FileScore > 0 && topFile - o.FileScore <= 0.12).ToList();
            if (network && close.Count > 1)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (var u in close.Select(o => o.Upload).Distinct().Take(6))
                {
                    if (clock.Elapsed.TotalSeconds > 15 || DeepFileMatchV2211.BudgetExpired) break;
                    if (u.Entries.Any(e => e.HasCrc)) continue;
                    var h = ReadHeaders(u);
                    if (h != null && h.Count > 0) MergeEntries(u, h);
                }
                // Rebuild split options if headers added information.
                var rebuilt = new List<Option>();
                foreach (var u in uploads) if (u != null) rebuilt.AddRange(Split(u));
                foreach (var o in rebuilt)
                {
                    double exact = CompareFiles(local, o, false);
                    double loose = exact < 0.6 && local.Count > 0 ? CompareFiles(local, o, true) : 0;
                    o.FileScore = Math.Max(exact, loose);
                }
                res.Options = rebuilt;
                tok = res.Options.Select(OptionTokens).ToList();
            }

            var crcAdjust = new Dictionary<Option, double>();
            var crcCandidates = res.Options.Where(o => o.FileScore > 0 && topFile - o.FileScore <= 0.12).ToList();
            if (src.Crc != null && crcCandidates.Count > 0 && crcCandidates.Any(o => o.Files.Values.Any(e => e.HasCrc)))
            {
                var paths = src.Files.Keys.Where(p => crcCandidates.Any(o => { DeepFileMatchV2211.ArcEntry e; return o.Files.TryGetValue(p, out e) && e.HasCrc; })).ToList();
                // Prefer files whose checksums differ between the candidate uploads.
                paths = paths.OrderByDescending(p => crcCandidates.Select(o => { DeepFileMatchV2211.ArcEntry e; return o.Files.TryGetValue(p, out e) && e.HasCrc ? e.Crc32.ToString() : "-"; }).Distinct().Count())
                    .ThenBy(p => src.Files[p] < 0 ? long.MaxValue : src.Files[p]).ToList();
                var got = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
                int crcLimit = crcCandidates.Count > 1 ? 6 : 2;
                foreach (var p in paths.Take(crcLimit))
                {
                    if (DeepFileMatchV2211.BudgetExpired) break;
                    uint? c = null;
                    try { c = src.Crc(p); } catch (OperationCanceledException) { throw; } catch { }
                    if (c.HasValue) got[p] = c.Value;
                }
                foreach (var o in crcCandidates)
                {
                    int same = 0, diff = 0, slotCount = 0;
                    foreach (var kv in got)
                    {
                        DeepFileMatchV2211.ArcEntry e;
                        if (!o.Files.TryGetValue(kv.Key, out e) || !e.HasCrc) continue;
                        if (e.Crc32 == kv.Value) same++; else diff++;
                        slotCount++;
                    }
                    if (slotCount == 0)
                    {
                        // Reslotted files: compare checksums ignoring the costume slot.
                        foreach (var kv in got)
                        {
                            string sp = SkinFileMatchV226.Slotless(kv.Key);
                            var e = o.Files.Where(x => SkinFileMatchV226.Slotless(x.Key) == sp).Select(x => x.Value).FirstOrDefault(x => x.HasCrc);
                            if (e == null) continue;
                            if (e.Crc32 == kv.Value) same++; else diff++;
                            slotCount++;
                        }
                    }
                    if (slotCount > 0) crcAdjust[o] = 0.30 * ((double)(same - diff) / slotCount);
                }
            }

            for (int i = 0; i < res.Options.Count; i++)
            {
                var o = res.Options[i];
                var t = tok[i];
                int yes = 0, conflict = 0;
                foreach (var d in distinctive)
                {
                    if (!folderTokens.Contains(d)) continue;
                    if (t.Contains(d)) yes++; else conflict++;
                }
                double name = 0;
                if (yes + conflict > 0) name = (double)(yes - conflict) / (yes + conflict);

                // Compact folder names such as "emmiridleyeffects" still contain the distinctive upload word.
                double exactName = 0;
                string compactFolder = Regex.Replace((src.Folder ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
                string compactUp = Regex.Replace(Regex.Replace((o.Upload.Name ?? "").ToLowerInvariant(), "[.](zip|rar|7z)$", ""), "[^a-z0-9]", "");
                string subLeaf = (o.Subfolder ?? "").TrimEnd('/');
                if (subLeaf.Contains("/")) subLeaf = subLeaf.Substring(subLeaf.LastIndexOf('/') + 1);
                string compactSub = Regex.Replace(subLeaf.ToLowerInvariant(), "[^a-z0-9]", "");
                if (compactFolder.Length > 0 && (compactFolder == compactUp || compactFolder == compactSub)) exactName = 1;
                else if (compactFolder.Length > 0 && yes == 0)
                {
                    foreach (var d in distinctive)
                        if (d.Length >= 4 && t.Contains(d) && compactFolder.EndsWith(d, StringComparison.Ordinal))
                        {
                            // Avoid treating "without…" as containing "with…": only whole distinctive words of length >= 4.
                            name = Math.Max(name, 0.7);
                        }
                }

                double prev = 0;
                if (previous != null)
                {
                    double sim = NameSim((previous.FileName ?? "") + " " + (previous.Subfolder ?? ""), (o.Upload.Name ?? "") + " " + (o.Subfolder ?? ""));
                    var pd = previousTokens.Where(distinctive.Contains).ToList();
                    if (pd.Count > 0) sim = 0.5 * sim + 0.5 * ((double)pd.Count(t.Contains) / pd.Count);
                    prev = sim;
                }

                double crc;
                crcAdjust.TryGetValue(o, out crc);
                if (anyFiles)
                {
                    double n = 0.065 * name + 0.025 * exactName;
                    double p = previous != null ? 0.08 * prev : 0;
                    // Names never rescue an upload that does not contain the installed files.
                    if (o.FileScore <= 0) { n = 0; p = previous != null && local.Count == 0 ? p : 0; }
                    o.Score = o.FileScore + n + p + crc;
                }
                else
                {
                    o.Score = 0.35 * Math.Max(0, name) + 0.35 * exactName + (previous != null ? 0.5 * prev : 0);
                    if (o.Score == 0 && previous == null) o.Score = 0.2 * NameSim(src.Folder, o.Upload.Name + " " + o.Subfolder);
                }
            }

            DemoteOtherSlotUploadsV2218(local, res.Options);
            var ordered = res.Options.OrderByDescending(o => o.Score).ToList();
            var best = ordered[0];
            double bestScore = best.Score;
            bool weak = anyFiles ? best.FileScore < 0.25 : best.Score <= 0.001;
            if (res.Options.Count == 1)
            {
                // v2.2.25: one current upload containing one variant is the only possible choice.
                weak = false;
            }
            var ties = ordered.Where(o => bestScore - o.Score <= 0.012).ToList();
            res.Best = best;
            res.Ties = ties;
            if (weak || ties.Count > 1)
            {
                bool knownFiles = local.Count > 0 && res.Options.All(o => o.Files.Count > 0);
                string state = "pending";
                if (knownFiles && res.Options.All(o => o.FileScore < 0.25)) state = "mismatch";
                else if (!weak && ties.Count > 1) state = "ambiguous";
                res.Link = new UploadLinkV2218
                {
                    ModId = modId,
                    Status = state,
                    CheckedV2225 = state != "pending",
                    Files = previous != null && previous.Files != null && previous.Files.Count > 0 ? previous.Files.ToList() : local.Keys.Take(300).ToList()
                };
                if (previous != null)
                {
                    // Remember what was previously linked so a later manual or automatic retry has context.
                    res.Link.FileName = previous.FileName;
                    res.Link.Subfolder = previous.Subfolder;
                }
                return res;
            }
            res.Link = MakeLink(modId, best);
            return res;
        }

        public static UploadLinkV2218 MakeLink(string modId, Option o)
        {
            return new UploadLinkV2218
            {
                ModId = modId ?? "", FileId = o.Upload.Id ?? "", FileName = o.Upload.Name ?? "", Subfolder = o.Subfolder ?? "",
                Status = "matched", Md5 = o.Upload.Md5 ?? "", Files = o.Files.Keys.Take(300).ToList()
            };
        }
    }
}
