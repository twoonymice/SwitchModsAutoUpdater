// v1.3.5: Companion/data-file bundling. A catalog entry with "companion_of": "<parent id>" (e.g. MoonyDetect GeoIP DB ->
// MoonyDetect) is merged into its parent mod's single row on the same page, and updates/installs/uninstalls handle both together.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchAutoUpdater
{
    public static class CompanionBundling
    {
        public static bool IsCompanion(CatalogEntry e) { return e != null && !string.IsNullOrEmpty(e.CompanionOf); }

        public static List<CatalogEntry> CompanionsOf(string parentId, List<CatalogEntry> catalog = null)
        {
            if (string.IsNullOrEmpty(parentId)) return new List<CatalogEntry>();
            if (catalog == null) catalog = Catalog.Load();
            return catalog.Where(e => string.Equals(e.CompanionOf, parentId, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // Scan-time merge: attach companion components to their detected parent; an orphan companion (parent not installed)
        // is shown once under the parent's name; a missing companion without its parent is dropped.
        public static void Merge(ScanResult res, List<CatalogEntry> catalog)
        {
            if (res == null || catalog == null) return;
            var companions = res.Components.Where(c => IsCompanion(c.Entry)).ToList();
            foreach (var comp in companions)
            {
                string pid = comp.Entry.CompanionOf;
                var parentEntry = catalog.FirstOrDefault(e => string.Equals(e.Id, pid, StringComparison.OrdinalIgnoreCase));
                if (parentEntry == null) continue;
                var parent = res.Components.FirstOrDefault(c => c.Entry != null && string.Equals(c.Entry.Id, pid, StringComparison.OrdinalIgnoreCase) && !c.IsDisabledPlugin);
                if (parent != null)
                {
                    parent.Companions.Add(comp);
                    res.Components.Remove(comp);
                    res.Log.Add("Bundled " + comp.Name + " into the " + parent.Name + " row.");
                }
                else if (comp.NotInstalled)
                {
                    res.Components.Remove(comp);
                }
                else
                {
                    comp.CompanionParent = parentEntry;
                    comp.Name = parentEntry.Name;
                    comp.Category = parentEntry.Category;
                    res.Log.Add(comp.Entry.Name + " found without " + parentEntry.Name + " — shown as " + parentEntry.Name + ".");
                }
            }
        }

        // Row-time: fold companion status into the parent row.
        public static void ApplyToRows(List<ComponentRow> rows, ScanResult scan, bool queryGitHub)
        {
            if (rows == null || scan == null) return;
            foreach (var c in scan.Components)
            {
                if (c.Entry == null) continue;
                if (c.CompanionParent != null)
                {
                    var orow = rows.FirstOrDefault(r => r.CatalogId == c.Entry.Id);
                    if (orow == null) continue;
                    orow.CatalogId = c.CompanionParent.Id;
                    orow.Repo = c.CompanionParent.Repo;
                    orow.Component = c.CompanionParent.Name;
                    orow.CompanionPaths = c.Entry.TargetPath;
                    orow.Installed = c.CompanionParent.Name + " plugin missing";
                    orow.Status = "Update available"; orow.StatusKind = "update";
                    orow.Compat = c.Entry.Name + " is at sd:/" + c.Entry.TargetPath + " but " + c.CompanionParent.Name + " itself is not installed — click Update to install " + c.CompanionParent.Name + " together with its data file";
                    continue;
                }
                if (c.Companions.Count == 0) continue;
                var row = rows.FirstOrDefault(r => r.CatalogId == c.Entry.Id);
                if (row == null) continue;
                var notes = new List<string>();
                bool needs = false, missing = false;
                foreach (var comp in c.Companions)
                {
                    var tmp = new ComponentRow();
                    AssetStatus.Apply(tmp, comp, queryGitHub);
                    string label = comp.Entry.Name;
                    if (comp.NotInstalled) { missing = true; needs = true; notes.Add(label + " missing at sd:/" + comp.Entry.TargetPath); }
                    else if (tmp.StatusKind == "update") { needs = true; notes.Add(label + " outdated (differs from " + (tmp.Latest ?? "") + ")"); }
                    else notes.Add(label + " " + (tmp.Status ?? "").ToLowerInvariant());
                    if (queryGitHub && (row.Latest == "—" || string.IsNullOrEmpty(row.Latest)) && !string.IsNullOrEmpty(tmp.Latest)) row.Latest = tmp.Latest;
                    row.CompanionPaths = string.Join(";", c.Companions.Select(x => x.Entry.TargetPath).ToArray());
                }
                string note = string.Join("; ", notes.ToArray());
                if (needs && row.StatusKind != "update")
                {
                    row.Status = "Update available"; row.StatusKind = "update";
                    row.Compat = note + " — click Update to install it together with " + row.Component;
                }
                else
                {
                    row.Compat = (string.IsNullOrEmpty(row.Compat) || row.Compat == "—" ? "" : row.Compat + " · ") + note;
                }
                if (missing && (row.Installed ?? "").Length == 0) row.Installed = "installed";
            }
        }
    }
}
