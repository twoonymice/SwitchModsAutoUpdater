using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static partial class UploadMatchV2218
    {
        static bool SameUpload(UploadLinkV2218 l, Upload u)
        {
            if (l == null || u == null) return false;
            if (!string.IsNullOrEmpty(l.FileId) && !string.IsNullOrEmpty(u.Id)) return l.FileId == u.Id;
            return !string.IsNullOrEmpty(l.FileName) && string.Equals(l.FileName, u.Name, StringComparison.OrdinalIgnoreCase);
        }

        // Resolve the saved link against the page as it is now. Never silently choose the primary upload.
        public static Result Resolve(GbModMapping m, GbModProfile profile, bool network)
        {
            Result r = ResolveCoreV2225(m, profile, network);
            if (m == null || r == null || r.Link == null) return r;
            var old = m.Upload;
            if (old != null && !string.IsNullOrEmpty(old.ModId) && old.ModId != (m.ModId ?? "")) old = null;

            // A manual choice is never replaced by the one-time recheck.
            if (old != null && old.Manual && !old.Resolved) r.Link = old.Clone();
            else if (!r.Link.Resolved)
            {
                bool legacy = old != null && old.LegacyUnresolvedV2225;
                if (r.Options.Count == 0 || UploadCheckInterruptedV2225())
                {
                    if (old != null && !legacy && old.Status != "pending") r.Link = old.Clone();
                    else if (legacy) r.Link = old.Clone();   // keep legacy data so a later complete check can retry
                    else r.Link = PendingV2225(m.ModId, r.Link);
                }
                else if (!network && old != null && !legacy && !old.Resolved && old.Status != "pending" && old.CheckedV2225)
                {
                    r.Link = old.Clone();   // offline refresh keeps the result of the completed check
                }
                else if (!network)
                {
                    r.Link = old != null && (legacy || old.Resolved) ? old.Clone() : PendingV2225(m.ModId, r.Link);
                }
            }
            r.Link.ModId = m.ModId ?? "";
            return r;
        }

        static Result ResolveCoreV2225(GbModMapping m, GbModProfile profile, bool network)
        {
            if (m == null) return new Result { Link = new UploadLinkV2218 { Status = "unmatched" } };
            var ups = LoadUploads(m.ModId, profile, network);
            var old = m.Upload;
            if (old != null && !string.IsNullOrEmpty(old.ModId) && old.ModId != (m.ModId ?? "")) old = null;
            Result r = null;

            if (old == null)
            {
                // Older installs saved only the MD5 of the archive they installed.
                if (!string.IsNullOrEmpty(m.InstalledMd5))
                {
                    var same = ups.Where(u => !string.IsNullOrEmpty(u.Md5) && string.Equals(u.Md5, m.InstalledMd5, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (same.Count == 1)
                    {
                        r = Match(GetSource(m.Folder, network), same, m.Name, network, null);
                        var all = new List<Option>();
                        foreach (var u in ups) all.AddRange(Split(u));
                        r.Options = all;
                    }
                }
            }
            else if (old.Resolved)
            {
                var current = ups.FirstOrDefault(u => SameUpload(old, u));
                if (current != null)
                {
                    var options = Split(current);
                    Option keep = options.FirstOrDefault(o => string.Equals(o.Subfolder.TrimEnd('/'), (old.Subfolder ?? "").TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
                    if (keep == null && options.Count == 1 && string.IsNullOrEmpty(old.Subfolder)) keep = options[0];
                    if (keep == null && string.IsNullOrEmpty(old.Subfolder) && current.Entries.Count == 0)
                    {
                        keep = options.FirstOrDefault();
                    }
                    if (keep == null && !string.IsNullOrEmpty(old.Subfolder))
                    {
                        // The saved subfolder is unavailable because no file list could be read: keep the saved choice,
                        // and verify it against the downloaded archive before installing.
                        if (current.Entries.Count == 0)
                        {
                            var keepLink = old.Clone();
                            keepLink.FileName = current.Name;
                            keepLink.FileId = current.Id;
                            var placeholder = new Option { Upload = current, Subfolder = old.Subfolder };
                            var rr = new Result { Link = keepLink, Best = placeholder };
                            foreach (var u in ups) rr.Options.AddRange(Split(u));
                            return rr;
                        }
                    }
                    if (keep != null)
                    {
                        var link = MakeLink(m.ModId, keep);
                        link.Manual = old.Manual;
                        if (link.Files.Count == 0) link.Files = old.Files.ToList();
                        r = new Result { Link = link, Best = keep };
                        foreach (var u in ups) r.Options.AddRange(Split(u));
                    }
                    else
                    {
                        // Same upload, but its internal variant folder was renamed or removed.
                        r = Match(GetSource(m.Folder, network), new List<Upload> { current }, m.Name, network, old);
                        r.Link.ModId = m.ModId;
                        var all = new List<Option>();
                        foreach (var u in ups) all.AddRange(Split(u));
                        r.Options = all;
                    }
                }
                else
                {
                    var src = GetSource(m.Folder, network);
                    r = Match(src, ups, m.Name, network, old);
                    if (r.Link.Resolved && old.Manual) r.Link.Manual = true;
                }
            }
            else
            {
                // An ambiguous link stays ambiguous until the user chooses, unless a fresh comparison is now decisive.
                // Reuse the saved file snapshot when the mod folder is temporarily unavailable.
                var src = GetSource(m.Folder, network);
                if ((src.Files == null || src.Files.Count == 0) && old.Files != null && old.Files.Count > 0)
                {
                    var copy = new Source { Folder = src.Folder, Crc = src.Crc };
                    foreach (var f in old.Files) copy.Files[f] = -1;
                    src = copy;
                }
                r = Match(src, ups, m.Name, network, null);
            }

            if (r == null)
            {
                r = Match(GetSource(m.Folder, network), ups, m.Name, network, old);
            }
            r.Link.ModId = m.ModId ?? "";
            lock (gate) results[Key(m.Folder, m.ModId)] = r;
            return r;
        }

        public static void RememberPending(string folder, string id, UploadLinkV2218 link)
        {
            if (link == null) return;
            link.ModId = id ?? "";
            lock (gate) pending[Key(folder, id)] = link;
        }

        // Called before a single link is saved to the PC.
        public static void PrepareSave(GbModMapping entry, GbModProfile profile, bool network)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Folder) || string.IsNullOrEmpty(entry.ModId)) return;
            if (entry.Folder.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase) && profile != null && profile.Files.Count <= 1) return;
            try
            {
                if (entry.Upload != null && entry.Upload.ModId != entry.ModId) entry.Upload = null;
                UploadLinkV2218 chosen = null;
                lock (gate)
                {
                    if (pending.TryGetValue(Key(entry.Folder, entry.ModId), out chosen)) pending.Remove(Key(entry.Folder, entry.ModId));
                }
                if (chosen != null) { entry.Upload = chosen; return; }
                if (Program.SelfTestRunV1422 && UploadsHookForTest == null) return;
                if (network && profile == null) profile = GameBananaClient.FetchProfile(entry.ModId, true);
                var r = Resolve(entry, profile, network);
                if (r.Options.Count > 0 || entry.Upload != null) entry.Upload = r.Link;
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        public static GbModMapping GetMapping(string folder)
        {
            try
            {
                GbModMapping m;
                if (!string.IsNullOrEmpty(folder) && GameBananaClient.LoadMappings().TryGetValue(folder, out m)) return m;
            }
            catch { }
            return null;
        }

        public static void SaveLink(string folder, string modId, UploadLinkV2218 link)
        {
            var map = GameBananaClient.LoadMappings();
            GbModMapping m;
            if (map.TryGetValue(folder ?? "", out m) && m != null && m.ModId == modId)
            {
                m.Upload = link;
                GameBananaClient.SaveMappings(map);
            }
        }

        static string Pretty(string s)
        {
            s = (s ?? "").Replace('_', ' ').Replace('-', ' ').Trim();
            s = System.Text.RegularExpressions.Regex.Replace(s, "\\s+", " ");
            if (s.Length == 0) return "";
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        public static string Display(string page, string file, string description, string subfolder, string unused)
        {
            page = string.IsNullOrEmpty(page) ? "GameBanana" : page;
            string sub = (subfolder ?? "").TrimEnd('/');
            string variant = "";
            if (sub.Length > 0) variant = sub.Substring(sub.LastIndexOf('/') + 1);
            string stem = Path.GetFileNameWithoutExtension(file ?? "");
            if (variant.Length == 0)
            {
                var pageTokens = Tokens(page);
                var words = System.Text.RegularExpressions.Regex.Split(stem, "[^A-Za-z0-9]+").Where(w => w.Length > 0).ToList();
                var extra = words.Where(w => !pageTokens.Contains(Singular(w.ToLowerInvariant()))).ToList();
                string compactPage = System.Text.RegularExpressions.Regex.Replace(page.ToLowerInvariant(), "[^a-z0-9]", "");
                extra = extra.Where(w => compactPage.IndexOf(w.ToLowerInvariant(), StringComparison.Ordinal) < 0).ToList();
                if (extra.Count > 0) variant = string.Join(" ", extra.ToArray());
                else if (!string.IsNullOrEmpty(description)) variant = description.Length > 60 ? description.Substring(0, 60) : description;
            }
            else
            {
                var pageTokens = Tokens(page);
                string compactPage = System.Text.RegularExpressions.Regex.Replace(page.ToLowerInvariant(), "[^a-z0-9]", "");
                string compactVar = System.Text.RegularExpressions.Regex.Replace(variant.ToLowerInvariant(), "[^a-z0-9]", "");
                var extra = System.Text.RegularExpressions.Regex.Split(variant, "[^A-Za-z0-9]+")
                    .Where(w => w.Length > 0 && !pageTokens.Contains(Singular(w.ToLowerInvariant()))
                        && compactPage.IndexOf(w.ToLowerInvariant(), StringComparison.Ordinal) < 0).ToList();
                if (compactVar == compactPage) variant = "";
                else if (extra.Count > 0) variant = string.Join(" ", extra.ToArray());
            }
            variant = Pretty(variant);
            string f = file ?? "";
            return page + (variant.Length > 0 ? " — " + variant : "") + (f.Length > 0 ? " (" + f + ")" : "");
        }

        public static string DisplayLink(string page, UploadLinkV2218 l)
        {
            if (l == null) return page ?? "";
            string p = page ?? "GameBanana";
            if (l.Status == "pending" || l.LegacyUnresolvedV2225) return p + " — upload not identified yet";
            if (l.Status == "mismatch") return p + " — Files differ from these uploads: choose which upload to use";
            if (l.Ambiguous) return p + " — Ambiguous upload: choose which upload to use";
            return Display(page, l.FileName, "", l.Subfolder, "");
        }

        public static GbFileInfo FileFor(GbModProfile profile, UploadLinkV2218 link)
        {
            if (profile == null || profile.Files == null || link == null || !link.Resolved) return null;
            var byId = !string.IsNullOrEmpty(link.FileId) ? profile.Files.FirstOrDefault(f => FileId(f) == link.FileId) : null;
            if (byId != null) return byId;
            return profile.Files.FirstOrDefault(f => string.Equals(f.FileName, link.FileName, StringComparison.OrdinalIgnoreCase));
        }

        public static GbFileInfo StatusFile(GbModProfile profile, GbModMapping mapping)
        {
            if (mapping != null && mapping.Upload != null)
            {
                var f = FileFor(profile, mapping.Upload);
                if (f != null) return f;
                return null;
            }
            return profile != null ? profile.PrimaryFile : null;
        }

        // Find the saved subfolder inside an extracted archive. If it disappeared, compare extracted variants again.
        public static string SelectExtracted(string extracted, UploadLinkV2218 link)
        {
            if (link == null) return extracted;
            if (!link.Resolved) throw new InvalidOperationException("Choose which GameBanana upload to use before installing this mod.");
            string sub = (link.Subfolder ?? "").Replace('\\', '/');
            if (sub.Split('/').Any(p => p == ".." || p.Contains(":"))) throw new InvalidOperationException("Invalid saved archive subfolder.");
            string cur = extracted;
            bool found = true;
            foreach (var part in sub.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string next = Directory.GetDirectories(cur).FirstOrDefault(d => string.Equals(Path.GetFileName(d), part, StringComparison.OrdinalIgnoreCase));
                if (next == null) { found = false; break; }
                cur = next;
            }
            if (found)
            {
                if (sub.Length == 0)
                {
                    var roots = ExtractedOptions(extracted);
                    if (roots.Count == 1 && roots[0].Subfolder.Length > 0)
                    {
                        link.Subfolder = roots[0].Subfolder;
                        string only = extracted;
                        foreach (var part in link.Subfolder.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) only = Path.Combine(only, part);
                        return only;
                    }
                }
                if (sub.Length == 0 && link.Files.Count > 0)
                {
                    var all = ExtractedOptions(extracted);
                    if (all.Count > 1)
                    {
                        var root = all.FirstOrDefault(o => o.Subfolder.Length == 0);
                        if (root == null) found = false;
                        else return ModLinkEngine.FindModRoot(extracted) == extracted ? extracted : extracted;
                    }
                }
                if (found) return cur;
            }

            var options = ExtractedOptions(extracted);
            var src = new Source { Folder = sub.TrimEnd('/').Split('/').LastOrDefault() ?? "" };
            foreach (var f in link.Files ?? new List<string>()) src.Files[f] = -1;
            var archive = new Upload { Name = link.FileName, Entries = ExtractedEntries(extracted) };
            var r = Match(src, new List<Upload> { archive }, "", false, link);
            if (r.Link.Resolved && r.Best != null)
            {
                link.Subfolder = r.Best.Subfolder;
                string d = extracted;
                foreach (var p in r.Best.Subfolder.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) d = Path.Combine(d, p);
                return d;
            }
            if (options.Count == 0) throw new InvalidOperationException("The downloaded GameBanana upload does not contain the saved variant.");
            throw new InvalidOperationException("The downloaded GameBanana upload no longer clearly contains the saved variant \"" + sub.TrimEnd('/') + "\". Choose the upload again in Details.");
        }

        static List<DeepFileMatchV2211.ArcEntry> ExtractedEntries(string dir)
        {
            var res = new List<DeepFileMatchV2211.ArcEntry>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return res;
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                res.Add(new DeepFileMatchV2211.ArcEntry { Path = f.Substring(dir.Length).TrimStart('\\', '/').Replace('\\', '/'), Size = new FileInfo(f).Length });
            return res;
        }

        public static List<Option> ExtractedOptions(string dir)
        {
            return Split(new Upload { Entries = ExtractedEntries(dir) });
        }

        public static string Relative(string root, string dir)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(dir)) return "";
            string a = Path.GetFullPath(root).TrimEnd('\\', '/');
            string b = Path.GetFullPath(dir).TrimEnd('\\', '/');
            if (b.Length <= a.Length) return "";
            return b.Substring(a.Length).TrimStart('\\', '/').Replace('\\', '/') + "/";
        }

        public static void ResetForTest()
        {
            lock (gate) { listCache.Clear(); results.Clear(); sources.Clear(); pending.Clear(); }
        }
    }
}
