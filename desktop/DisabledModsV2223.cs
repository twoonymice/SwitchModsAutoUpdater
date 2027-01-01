// v2.2.23 (Eric): disabled mods/plugins can be linked and updated in place.
// "Include disabled mods in linking" and "Update disabled mods too" are independent and ON unless the user turns them off.
using System;
using System.IO;

namespace SwitchAutoUpdater
{
    public static class DisabledModsV2223
    {
        public static bool IncludeInLinking
        {
            get { return UiPrefsV166.ReadBoolPublicV2223("include_disabled_mods_in_linking", true); }
            set { UiPrefsV166.WriteBoolPublicV2223("include_disabled_mods_in_linking", value); }
        }

        public static bool UpdateDisabledToo
        {
            get { return UiPrefsV166.ReadBoolPublicV2223("update_disabled_mods_too", true); }
            set { UiPrefsV166.WriteBoolPublicV2223("update_disabled_mods_too", value); }
        }

        public static bool IsDisabledPath(string path)
        {
            string p = (path ?? "").Replace('\\', '/').ToLowerInvariant();
            return p.IndexOf("ultimate/disabled_mods/", StringComparison.Ordinal) >= 0
                || p.IndexOf("/skyline/plugins/temporarily disabled/", StringComparison.Ordinal) >= 0
                || p.IndexOf("switch/.overlays/disabled/", StringComparison.Ordinal) >= 0;
        }

        public static bool IsDisabledRow(ComponentRow row)
        {
            if (row == null) return false;
            if (row.IsDisabled) return true;
            return IsDisabledPath(row.SwitchPath);
        }

        public static bool SkipDisabledUpdate(ComponentRow row)
        {
            return IsDisabledRow(row) && !UpdateDisabledToo;
        }

        public static string TagName(string name, ComponentRow row)
        {
            name = name ?? "";
            if (!IsDisabledRow(row)) return name;
            if (name.IndexOf("(Disabled)", StringComparison.OrdinalIgnoreCase) >= 0) return name;
            return name + " (Disabled)";
        }

        // Destination for an update. Disabled items stay in their disabled folder and keep the installed file name.
        public static string UpdateDestination(string stagedRel, string installedSwitchPath)
        {
            string staged = (stagedRel ?? "").Replace('\\', '/').TrimStart('/');
            string installed = (installedSwitchPath ?? "").Replace('\\', '/').TrimStart('/');
            if (!IsDisabledPath(installed)) return staged;
            if (!UpdateDisabledToo) return staged;

            if (installed.IndexOf("ultimate/disabled_mods/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string folder = FolderAfter(installed, "ultimate/disabled_mods/");
                if (folder.Length == 0) return staged;
                string rest = staged;
                int mods = staged.IndexOf("ultimate/mods/", StringComparison.OrdinalIgnoreCase);
                if (mods >= 0)
                {
                    string after = staged.Substring(mods + "ultimate/mods/".Length);
                    int slash = after.IndexOf('/');
                    rest = slash >= 0 ? after.Substring(slash + 1) : "";
                }
                else
                {
                    int dis = staged.IndexOf("ultimate/disabled_mods/", StringComparison.OrdinalIgnoreCase);
                    if (dis >= 0)
                    {
                        string after = staged.Substring(dis + "ultimate/disabled_mods/".Length);
                        int slash = after.IndexOf('/');
                        rest = slash >= 0 ? after.Substring(slash + 1) : "";
                    }
                }
                string dest = "ultimate/disabled_mods/" + folder;
                return rest.Length > 0 ? dest + "/" + rest : dest;
            }

            int plug = installed.IndexOf("/skyline/plugins/temporarily disabled/", StringComparison.OrdinalIgnoreCase);
            if (plug >= 0 || installed.IndexOf("skyline/plugins/temporarily disabled/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string file = Path.GetFileName(installed.Replace('/', Path.DirectorySeparatorChar));
                string dir = installed;
                int cut = dir.LastIndexOf('/');
                if (cut > 0) dir = dir.Substring(0, cut);
                if (file.Length == 0) file = Path.GetFileName(staged.Replace('/', Path.DirectorySeparatorChar));
                return dir + "/" + file;
            }
            return staged;
        }

        static string FolderAfter(string path, string marker)
        {
            int i = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "";
            string rest = path.Substring(i + marker.Length).Trim('/');
            int slash = rest.IndexOf('/');
            return slash >= 0 ? rest.Substring(0, slash) : rest;
        }

        public static string CosmeticRemoteBase(string modFolder, string switchPath, bool installDisabledChoice)
        {
            string folder = modFolder ?? "";
            string p = (switchPath ?? "").Replace('\\', '/');
            bool disabled = installDisabledChoice || p.IndexOf("ultimate/disabled_mods/", StringComparison.OrdinalIgnoreCase) >= 0;
            if (disabled && (installDisabledChoice || UpdateDisabledToo))
                return "ultimate/disabled_mods/" + folder;
            return "ultimate/mods/" + folder;
        }
    
        // If this plugin is installed only in temporarily disabled, keep the update there and keep the installed file name.
        public static string PluginInstallPathV2223(IPushTarget target, string activeRemoteFile)
        {
            string active = (activeRemoteFile ?? "").Replace('\\', '/');
            if (target == null || active.Length == 0) return active;
            string file = Path.GetFileName(active.Replace('/', Path.DirectorySeparatorChar));
            int slash = active.LastIndexOf('/');
            string dir = slash > 0 ? active.Substring(0, slash) : "";
            string disabledDir = dir + "/temporarily disabled";
            try
            {
                if (target.Exists(active)) return active;
                string exact = disabledDir + "/" + file;
                if (target.Exists(exact)) return UpdateDisabledToo ? exact : active;
                foreach (var e in target.List(disabledDir))
                {
                    if (e == null || e.IsDir) continue;
                    if (e.Name.EndsWith(file, StringComparison.OrdinalIgnoreCase))
                        return UpdateDisabledToo ? disabledDir + "/" + e.Name : active;
                }
            }
            catch { }
            return active;
        }

}
}
