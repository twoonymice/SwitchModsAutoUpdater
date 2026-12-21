// v1.4.23: Bundle-safe auto-linker & partial-bundle update guard.
// - Preserves existing bundle metadata (Mode="bundle", BundleId, MemberFile) during category bulk auto-linking.
// - Automatically groups any 2+ bulk-matched rows resolving to the same GitHub repo or same GameBanana mod/pack ID
//   into a shared bundle instead of splitting them into independent single-file links.
// - Detects & flags/unchecks any candidate that appears to be an individual member of an already-bundled modpack
//   or shares a bundle with other installed mods.
// - Guards individual updates of any bundle member (GitHub BundleId or shared GameBanana pack) so whole-bundle
//   update remains the default and updating a single member triggers an explicit mismatch/conflict warning.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static class BundleGuardV1423
    {
        // Test hook for partial-bundle single-member update confirmation warning.
        // Params: (modName, bundleName, otherMembers) -> true to proceed anyway, false to abort.
        public static Func<string, string, List<string>, bool> PartialBundleConfirmHookForTest = null;

        public static string NormalizeBundleTargetKey(BulkLinkCandidateV1420 c)
        {
            if (c == null || string.IsNullOrWhiteSpace(c.LinkTarget)) return "";
            if (c.IsGameBanana) return "gb:" + c.LinkTarget.Trim().ToLowerInvariant();
            var n = SourceLinks.Normalize(c.LinkTarget);
            string repo = n.Ok && !string.IsNullOrEmpty(n.Repo) ? n.Repo : c.LinkTarget.Trim();
            return "gh:" + repo.Trim('/').ToLowerInvariant();
        }

        public static string MakeBundleIdFromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string slug = Regex.Replace(key.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
            if (key.StartsWith("gb:")) return "gb-pack-" + slug.Replace("gb-", "");
            return "bundle-" + slug.Replace("gh-", "");
        }

        static string DefaultMemberFile(ComponentRow r)
        {
            if (r == null) return "";
            if (r.IsCosmeticMod) return GbLinkHelper.FolderOf(r);
            var files = SourceLinks.DetectedFiles(r);
            if (files.Count > 0) return Path.GetFileName(files[0].Replace('\\', '/'));
            string p = (r.SwitchPath ?? "").Replace('\\', '/');
            return p.Length > 0 ? Path.GetFileName(p) : (r.Component ?? "");
        }

        // Applies all v1.4.23 bundle-safety rules to a list of bulk-link candidates prior to showing BulkLinkReviewDialogV1420.
        public static void ApplyBulkLinkGuards(List<BulkLinkCandidateV1420> candidates, IEnumerable<ComponentRow> allInstalledRows)
        {
            if (candidates == null || candidates.Count == 0) return;
            var installed = allInstalledRows != null ? allInstalledRows.Where(r => r != null).ToList() : new List<ComponentRow>();

            // Index already-installed / already-linked rows by GitHub repo, BundleId, and GameBananaId
            var installedByGbId = new Dictionary<string, List<ComponentRow>>(StringComparer.OrdinalIgnoreCase);
            var installedByGhRepo = new Dictionary<string, List<ComponentRow>>(StringComparer.OrdinalIgnoreCase);
            var installedByBundleId = new Dictionary<string, List<ComponentRow>>(StringComparer.OrdinalIgnoreCase);
            var gbMappings = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
            try { gbMappings = GameBananaClient.LoadMappings(); } catch { }

            foreach (var r in installed)
            {
                if (!string.IsNullOrEmpty(r.GameBananaId))
                {
                    List<ComponentRow> l;
                    if (!installedByGbId.TryGetValue(r.GameBananaId, out l)) { l = new List<ComponentRow>(); installedByGbId[r.GameBananaId] = l; }
                    l.Add(r);
                }
                var eff = SourceLinks.ResolveRow(r);
                if (eff != null && !eff.Unlinked && !string.IsNullOrEmpty(eff.Repo))
                {
                    string rk = eff.Repo.Trim('/').ToLowerInvariant();
                    List<ComponentRow> l;
                    if (!installedByGhRepo.TryGetValue(rk, out l)) { l = new List<ComponentRow>(); installedByGhRepo[rk] = l; }
                    l.Add(r);
                }
                if (eff != null && eff.IsBundle && !string.IsNullOrEmpty(eff.BundleId))
                {
                    List<ComponentRow> l;
                    if (!installedByBundleId.TryGetValue(eff.BundleId, out l)) { l = new List<ComponentRow>(); installedByBundleId[eff.BundleId] = l; }
                    l.Add(r);
                }
                string folder = r.IsCosmeticMod ? GbLinkHelper.FolderOf(r) : "";
                GbModMapping gm;
                if (folder.Length > 0 && gbMappings.TryGetValue(folder, out gm) && !string.IsNullOrEmpty(gm.BundleId))
                {
                    List<ComponentRow> l;
                    if (!installedByBundleId.TryGetValue(gm.BundleId, out l)) { l = new List<ComponentRow>(); installedByBundleId[gm.BundleId] = l; }
                    l.Add(r);
                }
            }

            // 1. Preserve existing bundle metadata on each candidate (from catalog / custom source / fingerprint).
            foreach (var c in candidates)
            {
                if (c == null || c.Row == null) continue;
                var eff = SourceLinks.ResolveRow(c.Row);
                if (eff != null && eff.IsBundle && !string.IsNullOrEmpty(eff.BundleId))
                {
                    c.Mode = "bundle";
                    if (string.IsNullOrEmpty(c.BundleId)) c.BundleId = eff.BundleId;
                    if (string.IsNullOrEmpty(c.MemberFile)) c.MemberFile = DefaultMemberFile(c.Row);
                }
                else if (c.Mode == "bundle" && string.IsNullOrEmpty(c.MemberFile))
                {
                    c.MemberFile = DefaultMemberFile(c.Row);
                }
            }

            // 2. Auto-group any 2+ bulk-matched rows resolving to the same GitHub repo or same GameBanana mod/pack ID.
            var byTarget = new Dictionary<string, List<BulkLinkCandidateV1420>>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in candidates)
            {
                string key = NormalizeBundleTargetKey(c);
                if (key.Length == 0) continue;
                List<BulkLinkCandidateV1420> grp;
                if (!byTarget.TryGetValue(key, out grp)) { grp = new List<BulkLinkCandidateV1420>(); byTarget[key] = grp; }
                grp.Add(c);
            }

            var groupedSet = new HashSet<BulkLinkCandidateV1420>();
            foreach (var kv in byTarget)
            {
                var grp = kv.Value;
                if (grp.Count < 2) continue;
                string sharedBid = grp.Select(x => x.BundleId).FirstOrDefault(b => !string.IsNullOrEmpty(b));
                if (string.IsNullOrEmpty(sharedBid)) sharedBid = MakeBundleIdFromKey(kv.Key);
                foreach (var c in grp)
                {
                    groupedSet.Add(c);
                    c.Mode = "bundle";
                    c.BundleId = sharedBid;
                    if (string.IsNullOrEmpty(c.MemberFile)) c.MemberFile = DefaultMemberFile(c.Row);
                    c.BundleBadge = "Shared Bundle (" + grp.Count + " mods)";
                    if (string.IsNullOrEmpty(c.BundleWarning))
                        c.BundleWarning = "Grouped into shared bundle '" + sharedBid + "' so these " + grp.Count + " mods update together without version mismatches.";
                }
            }

            // 3. Detect & flag/uncheck any candidate that appears to be an individual member of an already-bundled
            //    modpack or shares a bundle/repo/pack with other installed mods not included in this bulk link.
            var candidateRows = new HashSet<ComponentRow>(candidates.Where(x => x != null && x.Row != null).Select(x => x.Row));
            foreach (var c in candidates)
            {
                if (c == null || c.Row == null || string.IsNullOrEmpty(c.LinkTarget)) continue;
                var otherInstalled = new List<ComponentRow>();

                if (c.IsGameBanana)
                {
                    List<ComponentRow> sameGb;
                    if (installedByGbId.TryGetValue(c.LinkTarget.Trim(), out sameGb))
                        otherInstalled.AddRange(sameGb.Where(r => r != c.Row && !candidateRows.Contains(r)));
                }
                else
                {
                    var n = SourceLinks.Normalize(c.LinkTarget);
                    string rk = (n.Ok && !string.IsNullOrEmpty(n.Repo) ? n.Repo : c.LinkTarget).Trim('/').ToLowerInvariant();
                    List<ComponentRow> sameRepo;
                    if (installedByGhRepo.TryGetValue(rk, out sameRepo))
                        otherInstalled.AddRange(sameRepo.Where(r => r != c.Row && !candidateRows.Contains(r)));
                }
                if (!string.IsNullOrEmpty(c.BundleId))
                {
                    List<ComponentRow> sameBid;
                    if (installedByBundleId.TryGetValue(c.BundleId, out sameBid))
                        otherInstalled.AddRange(sameBid.Where(r => r != c.Row && !candidateRows.Contains(r)));
                }

                otherInstalled = otherInstalled.Distinct().ToList();
                bool looksLikeSubModOfPack = !groupedSet.Contains(c) && (
                    otherInstalled.Count > 0 ||
                    (c.Mode == "bundle" && !string.IsNullOrEmpty(c.BundleId))
                );

                if (looksLikeSubModOfPack)
                {
                    c.BundleFlagged = true;
                    c.Checked = false;   // Unchecked by default in review dialog to prevent partial-bundle mismatch
                    c.Mode = "bundle";
                    if (string.IsNullOrEmpty(c.BundleId)) c.BundleId = MakeBundleIdFromKey(NormalizeBundleTargetKey(c));
                    if (string.IsNullOrEmpty(c.MemberFile)) c.MemberFile = DefaultMemberFile(c.Row);
                    c.BundleBadge = otherInstalled.Count > 0 ? ("Bundle Member (+" + otherInstalled.Count + " installed)") : "Bundle Member";
                    c.BundleWarning = otherInstalled.Count > 0
                        ? ("Shares bundle/pack with installed mod(s): " + string.Join(", ", otherInstalled.Select(x => x.Component).Take(3).ToArray()) + " — unchecked by default to prevent partial-bundle mismatch.")
                        : ("Individual member of bundle '" + c.BundleId + "' — unchecked by default; review before linking.");
                }
            }
        }

        // Finds all installed bundle members for a row (GitHub BundleId OR shared GameBanana pack/mod ID).
        public static List<ComponentRow> FindBundleMembers(ComponentRow row, IEnumerable<ComponentRow> allRows, out string bundleName)
        {
            bundleName = "";
            var result = new List<ComponentRow>();
            if (row == null) return result;
            var all = allRows != null ? allRows.Where(r => r != null).ToList() : new List<ComponentRow>();

            if (row.IsCosmeticMod)
            {
                string gbId = (row.GameBananaId ?? "").Trim();
                string folder = GbLinkHelper.FolderOf(row);
                var mappings = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
                try { mappings = GameBananaClient.LoadMappings(); } catch { }
                GbModMapping myMap;
                string myBid = (folder.Length > 0 && mappings.TryGetValue(folder, out myMap) && !string.IsNullOrEmpty(myMap.BundleId)) ? myMap.BundleId : "";

                if (gbId.Length > 0 || myBid.Length > 0)
                {
                    foreach (var r in all)
                    {
                        if (!r.IsCosmeticMod) continue;
                        string rGb = (r.GameBananaId ?? "").Trim();
                        string rF = GbLinkHelper.FolderOf(r);
                        GbModMapping rMap;
                        string rBid = (rF.Length > 0 && mappings.TryGetValue(rF, out rMap) && !string.IsNullOrEmpty(rMap.BundleId)) ? rMap.BundleId : "";
                        bool match = (gbId.Length > 0 && rGb.Equals(gbId, StringComparison.OrdinalIgnoreCase))
                            || (myBid.Length > 0 && rBid.Equals(myBid, StringComparison.OrdinalIgnoreCase));
                        if (match && !result.Contains(r)) result.Add(r);
                    }
                    if (result.Count > 1)
                    {
                        bundleName = myBid.Length > 0 ? myBid : ("GameBanana #" + gbId);
                        return result;
                    }
                }
                return new List<ComponentRow> { row };
            }

            var eff = SourceLinks.ResolveRow(row);
            if (eff != null && eff.IsBundle)
            {
                var members = SourceLinks.BundleMembersInstalled(row, all);
                bundleName = !string.IsNullOrEmpty(eff.BundleName) ? eff.BundleName : (!string.IsNullOrEmpty(eff.BundleId) ? eff.BundleId : eff.Repo);
                return members.Count > 0 ? members : new List<ComponentRow> { row };
            }
            return new List<ComponentRow> { row };
        }

        // Explicit confirmation warning when the user selects "Update this mod only" on a multi-member bundle.
        public static bool ConfirmSingleMemberPartialUpdate(Window owner, string modName, string bundleName, List<string> otherMembers)
        {
            var others = otherMembers ?? new List<string>();
            if (PartialBundleConfirmHookForTest != null)
                return PartialBundleConfirmHookForTest(modName, bundleName, others);

            string msg = "WARNING — Partial Bundle Update\n\n" +
                "You are about to update only \"" + modName + "\" without updating the other installed member(s) of \"" + bundleName + "\":\n  - " +
                string.Join("\n  - ", others.ToArray()) + "\n\n" +
                "Updating one mod inside a bundle without keeping the rest caught up can cause version mismatches, shared-ABI crashes, or file conflicts.\n\n" +
                "Are you sure you want to update ONLY \"" + modName + "\"?";
            var res = owner != null && owner.IsVisible
                ? MessageBox.Show(owner, msg, "Partial Bundle Update Warning", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                : MessageBox.Show(msg, "Partial Bundle Update Warning", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            return res == MessageBoxResult.Yes;
        }
    }
}
