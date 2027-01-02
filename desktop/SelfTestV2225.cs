// v2.2.25: offline test for neutral Quick Scan upload state, single-upload selection and legacy rechecks.
using System;
using System.Collections.Generic;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2225
    {
        static UploadMatchV2218.Upload Up(string id, params string[] paths)
        {
            var u = new UploadMatchV2218.Upload { Id = id, Name = "upload_" + id + ".zip", Url = "https://gamebanana.com/dl/" + id };
            foreach (var p in paths) u.Entries.Add(new DeepFileMatchV2211.ArcEntry { Path = p, Size = 100 });
            u.File = new GbFileInfo { FileId = id, FileName = u.Name, DownloadUrl = u.Url };
            return u;
        }

        public static void Run(Action<string, bool, string> check)
        {
            const string name = "264. v2.2.25: Quick Scan upload checks stay neutral until resolved; single uploads and legacy links resolve";
            var oldUploads = UploadMatchV2218.UploadsHookForTest;
            var oldSource = UploadMatchV2218.SourceHookForTest;
            bool ok = false;
            string err = "";
            try
            {
                UploadMatchV2218.ResetForTest();
                string path = "stage/test/model.numdlb";
                var single = Up("1", "Only/" + path);
                var second = Up("2", "Second/" + path);
                var different = Up("3", "Different/ui/other/icon.bntx");
                var current = new List<UploadMatchV2218.Upload>();
                UploadMatchV2218.UploadsHookForTest = id => current;
                UploadMatchV2218.SourceHookForTest = folder =>
                {
                    var s = new UploadMatchV2218.Source { Folder = folder };
                    s.Files[path] = 100;
                    return s;
                };

                var h = new ScanHintsV2200 { Folder = "v2225 test stage" };
                var c = new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "992225", Name = "Test" } };
                UploadMatchV2218.AfterScan(h, new List<RankedCandidateV2200> { c }, false, System.Threading.CancellationToken.None);
                var quick = UploadMatchV2218.CachedResult(h.Folder, "992225");
                ok = quick != null && quick.Link.Status == "pending" && !quick.Link.ShowWarningV2225
                    && UploadMatchV2218.DisplayLink("Test", quick.Link).Contains("upload not identified yet") && c.Hints.Count == 0;

                var cached = new BulkCandV2200 { Hints = "title ✓ · upload ambiguous: choose which GameBanana upload to use" };
                UploadMatchV2218.CleanCachedUploadHintsV2225(new List<BulkCandV2200> { cached });
                if (cached.Hints != "title ✓") { ok = false; err += " cached hints=" + cached.Hints; }

                // Linking resolves the upload. The only current upload is selected automatically.
                current.Add(Up("1", "Only/ui/changed/icon.bntx"));
                var link = new GbModMapping { Folder = h.Folder, ModId = "992225", Name = "Test", Upload = quick.Link };
                UploadMatchV2218.PrepareSave(link, new GbModProfile { ModId = "992225", Name = "Test" }, true);
                if (link.Upload == null || !link.Upload.Resolved || link.Upload.FileId != "1") { ok = false; err += " single=" + (link.Upload == null ? "null" : link.Upload.Status); }
                UploadMatchV2218.PrepareSave(link, null, false);
                if (link.Upload == null || !link.Upload.Resolved) { ok = false; err += " single lost on offline save"; }

                current.Clear(); current.Add(single); current.Add(second);
                var both = UploadMatchV2218.Identify(h.Folder, "992225", null, true);
                if (both.Link.Status != "ambiguous" || !both.Link.ShowWarningV2225) { ok = false; err += " both=" + both.Link.Status; }

                var bundle = Up("4", "SecondA/" + path, "SecondB/" + path);
                current.Clear(); current.Add(bundle);
                var variants = UploadMatchV2218.Identify(h.Folder, "992225", null, true);
                if (variants.Link.Resolved) { ok = false; err += " multiple variants auto-selected"; }

                var offline = UploadMatchV2218.Identify("v2225 offline", "992225", null, false);
                if (offline.Link.Status != "pending" || offline.Link.ShowWarningV2225) { ok = false; err += " offline=" + offline.Link.Status; }

                current.Clear(); current.Add(different); current.Add(Up("5", "Other/ui/other/second.bntx"));
                var mismatch = UploadMatchV2218.Identify(h.Folder, "992225", null, true);
                if (mismatch.Link.Status != "mismatch" || !UploadMatchV2218.DisplayLink("Test", mismatch.Link).Contains("Files differ")) { ok = false; err += " mismatch=" + mismatch.Link.Status; }

                // Old saved ambiguous links are rechecked once; manual choices are kept.
                current.Clear(); current.Add(single);
                var legacy = new GbModMapping { Folder = h.Folder, ModId = "992225", Upload = new UploadLinkV2218 { ModId = "992225", Status = "ambiguous" } };
                var migrated = UploadMatchV2218.Resolve(legacy, null, true).Link;
                if (!migrated.Resolved || migrated.FileId != "1") { ok = false; err += " legacy=" + migrated.Status; }

                current.Clear(); current.Add(single); current.Add(second);
                legacy.Upload = UploadMatchV2218.Resolve(legacy, null, true).Link;
                var reloaded = UploadLinkV2218.Decode(legacy.Upload.Encode());
                if (reloaded == null || !reloaded.CheckedV2225 || reloaded.LegacyUnresolvedV2225 || UploadMatchV2218.NeedsUploadCheckV2225(reloaded)) { ok = false; err += " legacy persistence"; }

                var manual = new GbModMapping { Folder = h.Folder, ModId = "992225", Upload = new UploadLinkV2218 { ModId = "992225", FileId = "2", FileName = second.Name, Subfolder = "Second/", Status = "matched", Manual = true } };
                current.Clear(); current.Add(single);
                var kept = UploadMatchV2218.Resolve(manual, null, true).Link;
                current.Add(second);
                var kept2 = UploadMatchV2218.Resolve(manual, null, true).Link;
                if (!kept.Manual || !kept2.Manual || kept2.FileId != "2") { ok = false; err += " manual=" + kept.FileId + "/" + kept2.FileId; }
            }
            catch (Exception ex) { ok = false; err += ex.ToString(); }
            finally
            {
                UploadMatchV2218.UploadsHookForTest = oldUploads;
                UploadMatchV2218.SourceHookForTest = oldSource;
                UploadMatchV2218.ResetForTest();
            }
            check(name, ok, err);
        }
    }
}
