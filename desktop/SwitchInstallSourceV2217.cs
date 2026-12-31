// v2.2.17 (Eric): the Switch page "Install from Link (Recommended)..." button saves the installed
// component's source permanently in custom_sources.json, like the Smash button saves its GameBanana mapping.
// A source the user linked manually is never overwritten without asking.
using System;
using System.Collections.Generic;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static class SwitchInstallSourceV2217
    {
        // Test hook: return true to allow replacing a manually linked source. Null = ask the user.
        public static Func<string, string, string, bool> ConfirmReplaceForTest;
        public static string LastResultForTest = "";

        // Returns the source to save ("owner/repo" or a stable https page), or "" when there is none.
        public static string StableSource(string repo, string sourceUrl)
        {
            repo = (repo ?? "").Trim();
            if (repo.Length > 0 && repo.IndexOf('/') > 0 && !repo.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return repo;
            if (repo.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            {
                var n = SourceLinks.Normalize(repo);
                if (n != null && n.Ok && n.Repo.Length > 0) return n.Repo;
            }
            string u = (sourceUrl ?? "").Trim();
            if (u.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            {
                var n = SourceLinks.Normalize(u);
                if (n != null && n.Ok && n.Repo.Length > 0 && n.DirectUrl.Length == 0) return n.Repo;
            }
            // Direct download links with no repo or page stay unlinked.
            return "";
        }

        public static bool Save(ComponentRow row, string repo, string sourceUrl, Window owner, Action<string> log)
        {
            try
            {
                if (row == null) return false;
                string src = StableSource(repo, sourceUrl);
                if (src.Length == 0) { LastResultForTest = "no stable source"; return false; }
                string id = SourceLinks.RowKey(row);
                if (string.IsNullOrEmpty(id)) { LastResultForTest = "no key"; return false; }
                var custom = SourceLinks.LoadCustom();
                CustomSource existing;
                if (custom.TryGetValue(id, out existing) && existing != null && !string.IsNullOrEmpty(existing.Repo))
                {
                    if (string.Equals(existing.Repo.Trim(), src, StringComparison.OrdinalIgnoreCase)) { LastResultForTest = "already saved"; return true; }
                    bool replace;
                    if (ConfirmReplaceForTest != null) replace = ConfirmReplaceForTest(row.Component ?? id, existing.Repo, src);
                    else
                    {
                        var res = MessageBox.Show(owner, "\"" + (row.Component ?? id) + "\" is already linked to " + existing.Repo + ".\n\nReplace that link with " + src + "?",
                            "Keep your linked source?", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                        replace = res == MessageBoxResult.Yes;
                    }
                    if (!replace)
                    {
                        LastResultForTest = "kept manual link";
                        if (log != null) log("Kept the existing linked source " + existing.Repo + " for \"" + (row.Component ?? id) + "\".");
                        return false;
                    }
                }
                SourceLinks.SetCustom(id, new CustomSource { Id = id, Repo = src, Mode = "single", Note = "Saved by Install from Link" });
                row.Repo = src;
                LastResultForTest = "saved " + src;
                if (log != null) log("Saved source " + src + " for \"" + (row.Component ?? id) + "\" in custom_sources.json.");
                return true;
            }
            catch (Exception ex) { LastResultForTest = "error " + ex.Message; return false; }
        }
    }
}
