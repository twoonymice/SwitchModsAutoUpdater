using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchAutoUpdater
{
    // v2.2.28: upload-level evidence for multi-upload GameBanana pages whose page title names a different variant
    // than the installed download (e.g. folder "red (Wifi) Training mode" on a page titled "... Dark Mode Training Mode +RGB").
    // Evidence comes from each upload's inner archive folder name and its file list (GameBanana RawFileList works for 7z/RAR too).
    public static class UploadFolderEvidenceV2228
    {
        public const string FolderHint = "installed folder name matches inner folder of upload";
        public const string SetHint = "installed file list matches upload exactly";

        internal static string Compact(string s)
        {
            return Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
        }

        static string LeafFolder(string sub)
        {
            string s = (sub ?? "").Replace('\\', '/').TrimEnd('/');
            int i = s.LastIndexOf('/');
            return i >= 0 ? s.Substring(i + 1) : s;
        }

        static bool IsGithub(RankedCandidateV2200 c)
        {
            string u = c != null && c.Gb != null ? (c.Gb.ProfileUrl ?? "") : "";
            return u.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static HashSet<string> Keys(IEnumerable<string> keys)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in keys)
            {
                string p = (k ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
                if (p.Length > 0) set.Add(p);
            }
            return set;
        }


        static readonly HashSet<string> Roots = new HashSet<string>(new[] { "ui", "fighter", "stage", "sound", "effect", "camera", "stream;", "prebuilt;", "assist", "item", "spirits", "param", "skyline" }, StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Wrappers = new HashSet<string>(new[] { "ultimate", "mods", "atmosphere", "contents" }, StringComparer.OrdinalIgnoreCase);

        static bool MetaName(string p)
        {
            string f = p ?? "";
            int i = f.LastIndexOf('/');
            if (i >= 0) f = f.Substring(i + 1);
            f = f.ToLowerInvariant();
            return f.Length == 0 || f == "info.toml" || f == "config.json" || f == "config.ini" || f == ".ds_store" || f == "desktop.ini"
                || f == "thumbs.db" || f.StartsWith("._") || f.StartsWith("readme") || (f.StartsWith("preview.") && !f.EndsWith(".nro"));
        }

        // Same relative key LocalSet uses: from the first Smash content root, otherwise the file name.
        static string RelKey(string rel)
        {
            string p = (rel ?? "").Replace('\\', '/').Trim('/');
            var parts = p.Split('/');
            for (int i = 0; i < parts.Length - 1; i++)
                if (Roots.Contains(parts[i])) return string.Join("/", parts.Skip(i).ToArray()).ToLowerInvariant();
            return parts[parts.Length - 1].ToLowerInvariant();
        }

        // Build one option per inner archive folder from the raw file list, keeping root files such as Thanks.txt
        // that UploadMatchV2218.Split drops because they are not under a Smash content root.
        internal static List<UploadMatchV2218.Option> InnerOptions(UploadMatchV2218.Upload u)
        {
            var groups = new Dictionary<string, UploadMatchV2218.Option>(StringComparer.OrdinalIgnoreCase);
            if (u == null || u.Entries == null) return new List<UploadMatchV2218.Option>();
            foreach (var e in u.Entries)
            {
                if (e == null || string.IsNullOrEmpty(e.Path)) continue;
                string p = e.Path.Replace('\\', '/').Trim('/');
                if (p.EndsWith("/") || MetaName(p)) continue;
                var parts = p.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;
                int start = 0;
                while (start < parts.Length - 1 && Wrappers.Contains(parts[start])) start++;
                // Directory components that can be an inner mod folder: anything before a content root, plus each directory.
                var dirs = new List<int>();
                for (int i = start; i < parts.Length - 1; i++)
                {
                    if (Roots.Contains(parts[i])) break;
                    dirs.Add(i);
                }
                if (dirs.Count == 0)
                {
                    Add(groups, u, "", string.Join("/", parts.Skip(start).ToArray()), e);
                    continue;
                }
                foreach (int i in dirs)
                {
                    string folder = string.Join("/", parts.Skip(start).Take(i - start + 1).ToArray());
                    string rel = string.Join("/", parts.Skip(i + 1).ToArray());
                    Add(groups, u, folder, rel, e);
                }
            }
            return groups.Values.ToList();
        }

        static void Add(Dictionary<string, UploadMatchV2218.Option> groups, UploadMatchV2218.Upload u, string folder, string rel, DeepFileMatchV2211.ArcEntry e)
        {
            UploadMatchV2218.Option o;
            if (!groups.TryGetValue(folder, out o))
            {
                o = new UploadMatchV2218.Option { Upload = u, Subfolder = folder };
                groups[folder] = o;
            }
            string key = RelKey(rel);
            if (key.Length > 0 && !o.Files.ContainsKey(key)) o.Files[key] = e;
        }

        // Picks the single upload option proven by folder name / exact file list, or null.
        internal static UploadMatchV2218.Option Choose(string folder, HashSet<string> local, List<UploadMatchV2218.Option> options, out bool folderHit, out bool setHit)
        {
            folderHit = false; setHit = false;
            if (options == null || options.Count == 0) return null;
            string cf = Compact(folder);
            var folderHits = new List<UploadMatchV2218.Option>();
            if (cf.Length >= 6)
            {
                foreach (var o in options)
                {
                    if (o == null || o.Upload == null) continue;
                    string leaf = Compact(LeafFolder(o.Subfolder));
                    if (leaf.Length >= 6 && leaf == cf && !folderHits.Any(x => x.Upload.Id == o.Upload.Id && x.Subfolder == o.Subfolder))
                        folderHits.Add(o);
                }
            }
            var setHits = new List<UploadMatchV2218.Option>();
            if (local != null && local.Count >= 3)
            {
                foreach (var o in options)
                {
                    if (o == null || o.Upload == null || o.Files.Count == 0) continue;
                    var ok = Keys(o.Files.Keys);
                    if (ok.Count == local.Count && ok.SetEquals(local)) setHits.Add(o);
                }
            }
            var setUploads = setHits.Select(o => o.Upload.Id + "|" + o.Subfolder).Distinct().ToList();
            var folderUploads = folderHits.Select(o => o.Upload.Id + "|" + o.Subfolder).Distinct().ToList();

            if (folderUploads.Count == 1)
            {
                var o = folderHits[0];
                // Folder name agrees: require the installed files to be present in that upload (allow harmless extras such as preview .png files).
                if (local != null && local.Count > 0 && o.Files.Count > 0)
                {
                    var ok = Keys(o.Files.Keys);
                    int present = local.Count(k => ok.Contains(k));
                    if (present * 10 < local.Count * 8) return null;
                }
                folderHit = true;
                setHit = setUploads.Count == 1 && setHits.Any(x => x.Upload.Id == o.Upload.Id);
                return o;
            }
            if (folderUploads.Count > 1) return null;
            if (setUploads.Count == 1)
            {
                setHit = true;
                return setHits[0];
            }
            return null;
        }

        public static List<RankedCandidateV2200> Apply(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, bool deep, CancellationToken ct)
        {
            if (!deep || h == null || ranked == null || ranked.Count == 0 || string.IsNullOrEmpty(h.Folder)) return ranked;
            if (Program.SelfTestRunV1422 && UploadMatchV2218.UploadsHookForTest == null) return ranked;
            try
            {
                var src = UploadMatchV2218.GetSource(h.Folder, true);
                var local = Keys(src != null && src.Files != null ? (IEnumerable<string>)src.Files.Keys : new string[0]);
                RankedCandidateV2200 winner = null;
                UploadMatchV2218.Option winOpt = null;
                bool winFolder = false, winSet = false;
                int winners = 0;
                foreach (var c in ranked.Take(8))
                {
                    ct.ThrowIfCancellationRequested();
                    if (c == null || c.Gb == null || string.IsNullOrEmpty(c.Gb.ModId) || IsGithub(c)) continue;
                    // Cached archive lists are enough; do not skip this pass just because the scan budget ended.
                    var ups = UploadMatchV2218.LoadUploads(c.Gb.ModId, c.Profile, true);
                    if (ups == null || ups.Count == 0) continue;
                    var opts = new List<UploadMatchV2218.Option>();
                    foreach (var u in ups)
                    {
                        if (u == null) continue;
                        var inner = InnerOptions(u);
                        if (inner.Count > 0) opts.AddRange(inner);
                        else opts.AddRange(UploadMatchV2218.Split(u));
                    }
                    if (opts.Count < 2) continue;   // single-upload pages are already resolved
                    bool fh, sh;
                    var pick = Choose(h.Folder, local, opts, out fh, out sh);
                    if (pick == null) continue;
                    winners++;
                    if (winner == null) { winner = c; winOpt = pick; winFolder = fh; winSet = sh; }
                }
                if (winner == null || winners != 1) return ranked;   // two pages claiming the same folder: do not guess

                string ht = winner.HintText ?? "";
                bool contradicted = ht.IndexOf("checksums differ", StringComparison.OrdinalIgnoreCase) >= 0
                    || ht.IndexOf("textures differ", StringComparison.OrdinalIgnoreCase) >= 0
                    || ht.IndexOf("fighter differs", StringComparison.OrdinalIgnoreCase) >= 0
                    || ht.IndexOf("fighter: ", StringComparison.OrdinalIgnoreCase) >= 0 && ht.IndexOf("\u2717", StringComparison.Ordinal) >= 0;
                if (contradicted) return ranked;

                winner.Hints.RemoveAll(x => x.StartsWith("variant differs") || x.StartsWith("variant missing") || x.StartsWith("upload ambiguous") || x.StartsWith("upload files differ") || x.StartsWith("upload: "));
                string upName = winOpt.Upload.Name ?? "";
                string leaf = LeafFolder(winOpt.Subfolder);
                if (winFolder) winner.Hints.Insert(0, FolderHint + " (" + leaf + ") \u2713");
                if (winSet) winner.Hints.Insert(winFolder ? 1 : 0, SetHint + " (" + local.Count + "/" + local.Count + ") \u2713");
                winner.Hints.Add("upload: " + (winner.Gb.Name ?? "") + (leaf.Length > 0 ? " \u2014 " + leaf : "") + " (" + upName + ")");
                int target = winFolder && winSet ? 96 : 92;
                if (winner.Confidence < target) winner.Confidence = target;
                winner.Order = Math.Max(winner.Order, winner.Confidence + 1);
                winner.Gb.HintsV2200 = winner.HintText;
                if (!string.IsNullOrEmpty(winOpt.Upload.Id))
                    UploadMatchV2218.RecordDatabaseUploadV2225(h.Folder, winner.Gb.ModId, winOpt.Upload.Id, upName, winOpt.Upload.Description ?? "");
                return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception rlEx) { RateLimitRetryV2221.NoteException(rlEx); return ranked; }
        }
    }
}
