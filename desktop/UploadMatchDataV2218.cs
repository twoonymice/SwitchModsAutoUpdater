using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SwitchAutoUpdater
{
    public static partial class UploadMatchV2218
    {
        static bool CanNetwork(bool network)
        {
            if (BackgroundUploadV2225 && UploadCooldownV2225()) return false;
            return network && !DeepFileMatchV2211.BudgetExpired && (!Program.SelfTestRunV1422 || UploadsHookForTest != null || HeaderHookForTest != null);
        }

        static void MergeEntries(Upload u, List<DeepFileMatchV2211.ArcEntry> more)
        {
            var map = new Dictionary<string, DeepFileMatchV2211.ArcEntry>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            foreach (var list in new[] { u.Entries, more })
            {
                if (list == null) continue;
                foreach (var e in list)
                {
                    if (e == null || string.IsNullOrEmpty(e.Path)) continue;
                    string k = Clean(e.Path);
                    DeepFileMatchV2211.ArcEntry old;
                    if (!map.TryGetValue(k, out old)) { map[k] = e; order.Add(k); }
                    else if ((!old.HasCrc && e.HasCrc) || (old.Size < 0 && e.Size >= 0)) map[k] = e;
                }
            }
            u.Entries = order.Select(k => map[k]).ToList();
        }

        static List<DeepFileMatchV2211.ArcEntry> ReadHeaders(Upload u)
        {
            try
            {
                if (HeaderHookForTest != null) return HeaderHookForTest(u);
                if (BackgroundUploadV2225) return null;   // background preview only reads page and file-list metadata
                if (!CanNetwork(true) || Program.SelfTestRunV1422 || string.IsNullOrEmpty(u.Url)) return null;
                string key = "crc:" + u.Url + ":" + u.Md5;
                lock (gate) { List<DeepFileMatchV2211.ArcEntry> hit; if (listCache.TryGetValue(key, out hit)) return hit; }
                string ext = Path.GetExtension(u.Name ?? "").ToLowerInvariant();
                List<DeepFileMatchV2211.ArcEntry> got = null;
                if (ext == ".zip") got = DeepFileMatchV2211.ReadZipEntries(u.Url, u.Size);
                else if (ext == ".rar" || ext == ".7z")
                {
                    var l = ext == ".rar" ? RarHeadersV229.ListWithCrc(u.Url, u.Size) : SkinFileMatchV226.SevenZipListWithCrcV2211(u.Url, u.Size);
                    if (l != null) got = l.Select(e => new DeepFileMatchV2211.ArcEntry { Path = e.Name, Size = e.Size, Crc32 = e.Crc32, HasCrc = e.HasCrc }).ToList();
                }
                if (got != null) lock (gate) listCache[key] = got;
                return got;
            }
            catch { return null; }
        }

        static GbModProfile CachedProfile(string id)
        {
            return GameBananaClient.CachedProfileV2218(id);
        }

        public static Source GetSource(string folder, bool network)
        {
            if (SourceHookForTest != null)
            {
                var t = SourceHookForTest(folder);
                if (t != null) return t;
            }
            var s = new Source { Folder = folder ?? "" };
            try
            {
                var row = new ComponentRow { Component = folder, ModFolder = folder, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + folder };
                string dir = SourceRankerV2200.ResolveDir(row);
                if (!string.IsNullOrEmpty(dir))
                {
                    var tree = new LocalModTreeV221(dir);
                    var orig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    s.Files = LocalSet(tree.AllFiles(), orig);
                    DeepFileMatchV2211.LocalCrcReaderV2217 reader = null;
                    bool tried = false;
                    s.Crc = delegate(string p)
                    {
                        if (!tried)
                        {
                            tried = true;
                            var h = new ScanHintsV2200 { Folder = folder, Display = folder, Dir = dir, TreeV226 = tree };
                            reader = DeepFileMatchV2211.CreateLocalCrcReaderV2217(h, CancellationToken.None);
                        }
                        string rel; uint c;
                        if (reader != null && orig.TryGetValue(p, out rel) && reader.TryGetCrc(rel, out c)) return c;
                        return null;
                    };
                    return s;
                }
                lock (gate)
                {
                    Source hit;
                    if (sources.TryGetValue(folder ?? "", out hit)) return hit;
                }
                if (network && !Program.SelfTestRunV1422)
                {
                    var h = SourceRankerV2200.Inspect(row, true);
                    if (h.TreeV226 != null) return Remember(h);
                }
                var cached = RelatedFilesV2218.FolderFiles(folder, null);
                foreach (var kv in cached) s.Files[kv.Key] = kv.Value;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return s;
        }

        public static Source Remember(ScanHintsV2200 h)
        {
            var orig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var s = new Source { Folder = h.Folder ?? "" };
            s.Files = LocalSet(h.TreeV226.AllFiles(), orig);
            DeepFileMatchV2211.LocalCrcReaderV2217 reader = null;
            bool tried = false;
            s.Crc = delegate(string p)
            {
                if (!tried) { tried = true; reader = DeepFileMatchV2211.CreateLocalCrcReaderV2217(h, CancellationToken.None); }
                string rel; uint c;
                if (reader != null && orig.TryGetValue(p, out rel) && reader.TryGetCrc(rel, out c)) return c;
                return null;
            };
            lock (gate) { if (sources.Count > 1000) sources.Clear(); sources[s.Folder] = s; }
            return s;
        }

        // Current profile wins: uploads removed from GameBanana are not brought back from an old cache.
        public static List<Upload> LoadUploads(string id, GbModProfile profile, bool network)
        {
            if (UploadsHookForTest != null) return UploadsHookForTest(id) ?? new List<Upload>();
            var res = new List<Upload>();
            if (string.IsNullOrEmpty(id)) return res;
            if (profile == null) profile = CachedProfile(id);
            if (profile == null && CanNetwork(network))
            {
                try { profile = GameBananaClient.FetchProfile(id, true); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            }
            SkinIndexV228.ModEntry skin = null;
            List<DeepFileMatchV2211.UploadIndex> deep = null;
            try { skin = SkinIndexV228.GetMod(id); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            try { deep = DeepFileMatchV2211.CachedUploadsV2218(id); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }

            if (profile != null && profile.Files != null && profile.Files.Count > 0)
            {
                foreach (var f in profile.Files)
                {
                    if (f == null) continue;
                    res.Add(new Upload { Id = FileId(f), Name = f.FileName ?? "", Url = f.DownloadUrl ?? "", Description = f.Description ?? "", Md5 = f.Md5 ?? "", Size = f.FileSize, File = f });
                }
            }
            else
            {
                if (skin != null && skin.Uploads != null)
                    foreach (var f in skin.Uploads)
                        if (f != null) res.Add(new Upload { Id = f.Id ?? "", Name = f.Name ?? "", Url = string.IsNullOrEmpty(f.Url) ? "https://gamebanana.com/dl/" + f.Id : f.Url, Size = f.Size });
                if (deep != null)
                    foreach (var d in deep)
                        if (d != null && !res.Any(u => Same(u, d.UploadId, d.Url, d.FileName)))
                            res.Add(new Upload { Id = d.UploadId ?? "", Name = d.FileName ?? "", Url = d.Url ?? "", Size = d.FileSize });
            }

            foreach (var u in res)
            {
                if (skin != null && skin.Uploads != null)
                    foreach (var f in skin.Uploads)
                        if (f != null && Same(u, f.Id, f.Url, f.Name))
                        {
                            if (f.Raw != null) MergeEntries(u, f.Raw.Where(p => !string.IsNullOrEmpty(p) && !p.EndsWith("/")).Select(p => new DeepFileMatchV2211.ArcEntry { Path = p }).ToList());
                            if (f.Sized != null) MergeEntries(u, f.Sized.Select(p => new DeepFileMatchV2211.ArcEntry { Path = p.Key, Size = p.Value }).ToList());
                        }
                if (deep != null)
                    foreach (var d in deep)
                        if (d != null && Same(u, d.UploadId, d.Url, d.FileName)) MergeEntries(u, d.Entries);

                string key = "raw:" + id + ":" + (u.Id.Length > 0 ? u.Id : u.Url);
                lock (gate)
                {
                    List<DeepFileMatchV2211.ArcEntry> hit;
                    if (listCache.TryGetValue(key, out hit)) MergeEntries(u, hit);
                    if (listCache.TryGetValue("crc:" + u.Url + ":" + u.Md5, out hit)) MergeEntries(u, hit);
                }
                if (u.Entries.Count == 0 && CanNetwork(network) && !Program.SelfTestRunV1422)
                {
                    string raw = "";
                    try { if (u.Id.Length > 0) raw = SkinIndexV228.GetText("https://gamebanana.com/apiv11/File/" + u.Id + "/RawFileList"); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                    var ents = new List<DeepFileMatchV2211.ArcEntry>();
                    if (!string.IsNullOrEmpty(raw) && !raw.StartsWith("{") && !raw.StartsWith("<"))
                        foreach (var line in raw.Replace("\r", "").Split('\n'))
                        {
                            string p = line.Trim();
                            if (p.Length > 0 && !p.EndsWith("/")) ents.Add(new DeepFileMatchV2211.ArcEntry { Path = p });
                        }
                    if (ents.Count == 0)
                    {
                        string ext = Path.GetExtension(u.Name ?? "").ToLowerInvariant();
                        if (ext == ".zip") { var h = ReadHeaders(u); if (h != null) ents = h; }
                        else if (ext == ".nro" || ext == ".ovl") ents.Add(new DeepFileMatchV2211.ArcEntry { Path = u.Name, Size = u.Size });
                    }
                    if (ents.Count > 0)
                    {
                        MergeEntries(u, ents);
                        lock (gate) listCache[key] = ents;
                    }
                }
                if (u.File == null)
                    u.File = new GbFileInfo { FileId = u.Id, FileName = u.Name, DownloadUrl = u.Url, FileSize = u.Size, Md5 = u.Md5, Description = u.Description };
            }
            return res;
        }

        static bool Same(Upload u, string id, string url, string name)
        {
            if (!string.IsNullOrEmpty(u.Id) && !string.IsNullOrEmpty(id)) return u.Id == id;
            if (!string.IsNullOrEmpty(u.Url) && !string.IsNullOrEmpty(url) && u.Url == url) return true;
            if (!string.IsNullOrEmpty(u.Id))
            {
                var m = System.Text.RegularExpressions.Regex.Match(url ?? "", "/dl/([0-9]+)");
                if (m.Success) return m.Groups[1].Value == u.Id;
            }
            return !string.IsNullOrEmpty(u.Name) && !string.IsNullOrEmpty(name) && string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase);
        }

        public static Result Identify(string folder, string id, GbModProfile profile, bool network)
        {
            var ups = LoadUploads(id, profile, network);
            var src = GetSource(folder, network);
            var r = Match(src, ups, profile != null ? profile.Name : "", network, null);
            r.Link.ModId = id ?? "";
            bool knownProfile = UploadsHookForTest != null || profile != null || CachedProfile(id) != null;
            if (!r.Link.Resolved)
            {
                if (!network || r.Options.Count == 0 || UploadCheckInterruptedV2225()) r.Link = PendingV2225(id, r.Link);
            }
            else if (!network && !knownProfile)
            {
                // An old file index alone does not prove how many current uploads the page has.
                r.Link = PendingV2225(id, r.Link);
            }
            if (network && (r.Link.Resolved || r.Link.ShowWarningV2225)) r.Link.CheckedV2225 = true;
            lock (gate)
            {
                Result before;
                if (!network && r.Link.Status == "pending" && results.TryGetValue(Key(folder, id), out before)
                    && before != null && before.Link != null && before.Link.Status != "pending" && before.Link.CheckedV2225)
                    return before;
                if (results.Count > 1000) results.Clear();
                results[Key(folder, id)] = r;
            }
            return r;
        }

        public static Result CachedResult(string folder, string id)
        {
            lock (gate) { Result r; if (results.TryGetValue(Key(folder, id), out r)) return r; }
            return null;
        }

        // v2.2.25: record a checksum-verified upload directly from the shared/local mod database.
        public static void RecordDatabaseUploadV2225(string folder, string modId, string fileId, string fileName, string desc)
        {
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(fileId)) return;
            var link = new UploadLinkV2218
            {
                ModId = modId,
                FileId = fileId,
                FileName = fileName ?? "",
                Status = "matched",
                CheckedV2225 = true
            };
            var res = new Result { Link = link };
            lock (gate)
            {
                if (results.Count > 1000) results.Clear();
                results[Key(folder, modId)] = res;
            }
        }

        public static void AfterScan(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, bool deep, CancellationToken ct)
        {
            if (h == null || ranked == null || ranked.Count == 0 || string.IsNullOrEmpty(h.Folder)) return;
            if (Program.SelfTestRunV1422 && UploadsHookForTest == null) return;
            try
            {
                if (h.TreeV226 != null) Remember(h);
                foreach (var c in ranked.Take(3))
                {
                    ct.ThrowIfCancellationRequested();
                    if (c == null || c.Gb == null || string.IsNullOrEmpty(c.Gb.ModId)) continue;
                    var r = Identify(h.Folder, c.Gb.ModId, c.Profile, deep && c == ranked[0]);
                    if (r.Options.Count <= 1 && !r.Link.Ambiguous && r.Link.Subfolder.Length == 0) continue;
                    if (r.Options.Count == 0) continue;
                    if (r.Link.Status == "pending" || (r.Link.Ambiguous && !r.Link.ShowWarningV2225)) continue;
                    string hint = r.Link.Status == "mismatch" ? "upload files differ: choose which GameBanana upload to use"
                        : r.Link.Ambiguous ? "upload ambiguous: choose which GameBanana upload to use" : "upload: " + DisplayLink(c.Gb.Name, r.Link);
                    if (!c.Hints.Contains(hint)) c.Hints.Add(hint);
                    c.Gb.HintsV2200 = c.HintText;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
        }
    }
}
