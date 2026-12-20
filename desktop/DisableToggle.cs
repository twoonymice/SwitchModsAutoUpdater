// v1.4.12: single Disable / Enable toggle per row (Status column, right of the status pill).
// Smash cosmetic mods: ultimate/mods/<mod> <-> ultimate/disabled_mods/<mod>
// Smash plugins:       skyline/plugins/<f>.nro <-> skyline/plugins/temporarily disabled/<f>.nro
// Sysmodules:          atmosphere/contents/<TID>/flags/boot2.flag <-> boot2.flag.disabled
// Overlays:            switch/.overlays/<f>.ovl <-> switch/.overlays/disabled/<f>.ovl
// Homebrew:            switch/<App> <-> switch/disabled/<App>
// Works over Wi-Fi FTP and offline SD card mode. Core boot/CFW pieces are protected (no toggle).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

namespace SwitchAutoUpdater
{
    public interface IRenameTarget
    {
        void Rename(string from, string to);
    }

    public partial class SdPushTarget : IRenameTarget
    {
        public void Rename(string from, string to)
        {
            string a = LocalRoot + from.Trim('/').Replace('/', '\\');
            string b = LocalRoot + to.Trim('/').Replace('/', '\\');
            Directory.CreateDirectory(Path.GetDirectoryName(b));
            if (Directory.Exists(a)) Directory.Move(a, b);
            else File.Move(a, b);
        }
    }

    public partial class FtpPushTarget : IRenameTarget
    {
        public void Rename(string from, string to)
        {
            string dstParent = ParentOf(to);
            if (dstParent.Length > 0) MakeDir(dstParent);
            var req = (FtpWebRequest)WebRequest.Create("ftp://" + FtpIp + ":" + FtpPort + "/" + EncodePath(from));
            req.Credentials = FtpCred; req.Method = WebRequestMethods.Ftp.Rename; req.UseBinary = true; req.UsePassive = true; req.KeepAlive = false;
            req.Timeout = 15000; req.ReadWriteTimeout = 60000;
            req.RenameTo = "/" + EncodePath(to);   // RNFR / RNTO
            using (var r = req.GetResponse()) { }
        }
        static string ParentOf(string rel) { rel = rel.Trim('/'); int i = rel.LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }
        static string EncodePath(string rel)
        {
            return string.Join("/", rel.Trim('/').Split('/').Select(p => Uri.EscapeDataString(p)).ToArray());
        }
    }

    public enum DisableKind { None, Cosmetic, Plugin, Sysmodule, Overlay, Homebrew }

    public class DisablePlan
    {
        public DisableKind Kind = DisableKind.None;
        public string From = "", To = "";
        public string Reason = "";
        public bool Disable;   // true = currently enabled -> disable; false = currently disabled -> enable
    }

    public class DisableResult
    {
        public bool Ok, Refused;
        public string Message = "";
        public string NewPath = "";
        public bool NowDisabled;
    }

    public static class DisableToggle
    {
        public const string CosmeticDisabledDir = "ultimate/disabled_mods";
        public const string PluginDisabledDirName = "temporarily disabled";
        public const string OverlayDisabledDir = "switch/.overlays/disabled";
        public const string HomebrewDisabledDir = "switch/disabled";
        public const string DisabledStatus = "Disabled";

        public static bool IsDisabledRow(ComponentRow r)
        {
            if (r == null) return false;
            if (r.IsDisabled) return true;
            string st = (r.Status ?? "").Trim();
            if (st.Equals(DisabledStatus, StringComparison.OrdinalIgnoreCase)) return true;
            string p = FirstPath(r.SwitchPath).ToLowerInvariant();
            return p.StartsWith(CosmeticDisabledDir + "/") || p.Contains("/plugins/" + PluginDisabledDirName + "/")
                || p.StartsWith(OverlayDisabledDir + "/") || p.StartsWith(HomebrewDisabledDir + "/");
        }

        static string FirstPath(string p)
        {
            p = (p ?? "").Trim();
            int par = p.IndexOf(" (", StringComparison.Ordinal); if (par > 0) p = p.Substring(0, par);
            int c = p.IndexOf(','); if (c > 0) p = p.Substring(0, c);
            return p.Trim().TrimStart('/').Replace('\\', '/');
        }

        static string NameOf(string rel) { rel = rel.TrimEnd('/'); int i = rel.LastIndexOf('/'); return i < 0 ? rel : rel.Substring(i + 1); }
        static string DirOf(string rel) { rel = rel.TrimEnd('/'); int i = rel.LastIndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }

        public static bool IsProtectedCore(ComponentRow r)
        {
            if (r == null) return true;
            string id = (r.CatalogId ?? "").ToLowerInvariant();
            string n = (r.Component ?? "").ToLowerInvariant();
            string cat = r.Category ?? "";
            if (cat == "CFW" || cat == "Patches") return true;
            if (id == "atmosphere" || id == "hekate" || id == "sigpatches" || id == "sys-patch" || id == "ozone") return true;
            if (n.StartsWith("atmosph") || n.StartsWith("hekate") || n.Contains("sigpatch") || n.StartsWith("sys-patch (") || n == "sys-patch") return true;
            if (n.StartsWith("ozone")) return true;
            if (id == "hb-daybreak" || id == "hb-haze" || id == "hb-reboot-payload") return true;
            if (n.StartsWith("daybreak") || n.StartsWith("haze") || n.StartsWith("reboot to payload")) return true;
            string p = FirstPath(r.SwitchPath).ToLowerInvariant();
            if (p == "atmosphere/package3" || p.StartsWith("bootloader/") || p == "hbmenu.nro") return true;
            return false;
        }

        public static bool IsFtpsrv(ComponentRow r)
        {
            if (r == null) return false;
            string id = (r.CatalogId ?? "").ToLowerInvariant();
            string n = (r.Component ?? "").ToLowerInvariant();
            string p = FirstPath(r.SwitchPath).ToUpperInvariant();
            return id == "ftpsrv" || n.Contains("ftpsrv") || p.StartsWith("ATMOSPHERE/CONTENTS/420000000000011B");
        }

        public const string FtpsrvWarning =
            "Disabling ftpsrv will turn OFF Wi-Fi FTP on your Switch after the next reboot.\n\n" +
            "After that, this app cannot reach the Switch over Wi-Fi. To turn ftpsrv back on you would need to put the SD card in your PC (or use USB) and click Enable in offline SD card mode.\n\n" +
            "Disable ftpsrv anyway?";

        // Needs the ftpsrv safety confirmation? Only when disabling ftpsrv.
        public static bool NeedsFtpsrvConfirmation(ComponentRow r) { return IsFtpsrv(r) && !IsDisabledRow(r); }

        public static DisableKind KindOf(ComponentRow r)
        {
            if (r == null) return DisableKind.None;
            if ((r.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase)) return DisableKind.None;
            if (IsProtectedCore(r)) return DisableKind.None;
            string cat = r.Category ?? "";
            string p = FirstPath(r.SwitchPath).ToLowerInvariant();
            if (r.IsCosmeticMod || cat == "Cosmetic Mod")
                return (p.StartsWith("ultimate/mods/") || p.StartsWith(CosmeticDisabledDir + "/")) ? DisableKind.Cosmetic : DisableKind.None;
            if (cat == "Smash Plugin") return p.Contains("/skyline/plugins/") && p.EndsWith(".nro") ? DisableKind.Plugin : DisableKind.None;
            if (cat == "Sysmodule") return p.StartsWith("atmosphere/contents/") ? DisableKind.Sysmodule : DisableKind.None;
            if (cat == "Overlay") return p.StartsWith("switch/.overlays/") && p.EndsWith(".ovl") ? DisableKind.Overlay : DisableKind.None;
            if (cat == "Homebrew App") return (p.StartsWith("switch/") && !p.StartsWith("switch/.overlays/")) ? DisableKind.Homebrew : DisableKind.None;
            return DisableKind.None;
        }

        public static bool CanToggle(ComponentRow r) { return KindOf(r) != DisableKind.None; }
        public static string ButtonText(ComponentRow r) { return IsDisabledRow(r) ? "Enable" : "Disable"; }

        public static DisablePlan Plan(ComponentRow r)
        {
            var plan = new DisablePlan { Kind = KindOf(r) };
            if (plan.Kind == DisableKind.None) { plan.Reason = "This item cannot be disabled from here."; return plan; }
            plan.Disable = !IsDisabledRow(r);
            string p = FirstPath(r.SwitchPath);
            string pl = p.ToLowerInvariant();
            switch (plan.Kind)
            {
                case DisableKind.Cosmetic:
                    {
                        string folder = NameOf(p);
                        plan.From = p;
                        plan.To = (plan.Disable ? CosmeticDisabledDir : "ultimate/mods") + "/" + folder;
                        break;
                    }
                case DisableKind.Plugin:
                    {
                        string file = NameOf(p);
                        string plugins = DirOf(p);
                        if (plugins.ToLowerInvariant().EndsWith("/" + PluginDisabledDirName)) plugins = DirOf(plugins);
                        plan.From = p;
                        plan.To = plan.Disable ? plugins + "/" + PluginDisabledDirName + "/" + file : plugins + "/" + file;
                        break;
                    }
                case DisableKind.Sysmodule:
                    {
                        string dir = p.TrimEnd('/') + "/flags/";
                        plan.From = dir + (plan.Disable ? "boot2.flag" : "boot2.flag.disabled");
                        plan.To = dir + (plan.Disable ? "boot2.flag.disabled" : "boot2.flag");
                        break;
                    }
                case DisableKind.Overlay:
                    {
                        string file = NameOf(p);
                        plan.From = p;
                        plan.To = plan.Disable ? OverlayDisabledDir + "/" + file : "switch/.overlays/" + file;
                        break;
                    }
                case DisableKind.Homebrew:
                    {
                        // switch/<App>/<x>.nro -> move the <App> folder; switch/<x>.nro -> move the file; same under switch/disabled/
                        string rest = pl.StartsWith(HomebrewDisabledDir + "/") ? p.Substring(HomebrewDisabledDir.Length + 1) : p.Substring("switch/".Length);
                        string top = rest.Contains("/") ? rest.Substring(0, rest.IndexOf('/')) : rest;
                        plan.From = (plan.Disable ? "switch" : HomebrewDisabledDir) + "/" + top;
                        plan.To = (plan.Disable ? HomebrewDisabledDir : "switch") + "/" + top;
                        // keep the row path pointing at the same .nro inside
                        plan.Reason = rest;   // relative remainder
                        break;
                    }
            }
            return plan;
        }

        public static Func<IPushTarget, int> HeartbeatHook = null;   // tests

        public static DisableResult Run(ComponentRow r, IPushTarget target, Action<string> progress)
        {
            var res = new DisableResult();
            Action<string> log = m => { if (progress != null) progress(m); };
            var plan = Plan(r);
            if (plan.Kind == DisableKind.None) { res.Message = plan.Reason; return res; }
            if (target == null) { res.Message = "Could not connect to the Switch over Wi-Fi FTP or find a Switch SD card."; return res; }
            string verb = plan.Disable ? "disable" : "enable";
            if (plan.Kind == DisableKind.Cosmetic || plan.Kind == DisableKind.Plugin)
            {
                int hb = HeartbeatHook != null ? HeartbeatHook(target) : PushEngine.HeartbeatState(target);
                if (hb == 1)
                {
                    res.Refused = true;
                    res.Message = "Could not " + verb + " " + r.Component + ": Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was changed.";
                    return res;
                }
            }
            try
            {
                var ren = target as IRenameTarget;
                if (ren == null) { res.Message = "This connection does not support moving files."; return res; }
                if (plan.Kind == DisableKind.Sysmodule)
                {
                    string flagsDir = DirOf(plan.From);
                    if (!plan.Disable) target.MakeDir(flagsDir);
                    if (!target.Exists(plan.From))
                    {
                        if (target.Exists(plan.To)) { /* already in the requested state */ }
                        else if (plan.Disable)
                        {
                            // No boot2.flag: write boot2.flag.disabled? Without boot2.flag the sysmodule is not started by boot2,
                            // but record the disabled state explicitly.
                            target.MakeDir(flagsDir);
                            string tmp = Path.GetTempFileName();
                            try { File.WriteAllBytes(tmp, new byte[0]); target.Put(plan.To, tmp); } finally { try { File.Delete(tmp); } catch { } }
                        }
                        else { res.Message = "Could not enable " + r.Component + ": sd:/" + plan.From + " was not found."; return res; }
                    }
                    else
                    {
                        if (target.Exists(plan.To)) target.DeleteFile(plan.To);
                        ren.Rename(plan.From, plan.To);
                    }
                }
                else
                {
                    if (!target.Exists(plan.From))
                    {
                        if (target.Exists(plan.To)) { /* already moved */ }
                        else { res.Message = "Could not " + verb + " " + r.Component + ": sd:/" + plan.From + " was not found."; return res; }
                    }
                    else
                    {
                        if (target.Exists(plan.To))
                        {
                            res.Message = "Could not " + verb + " " + r.Component + ": sd:/" + plan.To + " already exists. Nothing was changed.";
                            return res;
                        }
                        string parent = DirOf(plan.To);
                        if (parent.Length > 0) target.MakeDir(parent);
                        ren.Rename(plan.From, plan.To);
                    }
                    if (!target.Exists(plan.To))
                    {
                        res.Message = "Could not " + verb + " " + r.Component + ": sd:/" + plan.To + " was not found after moving.";
                        return res;
                    }
                }
                res.Ok = true;
                res.NowDisabled = plan.Disable;
                res.NewPath = NewRowPath(r, plan);
                res.Message = (plan.Disable ? "Disabled " : "Enabled ") + r.Component + ": " + (plan.Kind == DisableKind.Sysmodule ? "sd:/" + plan.To : "moved sd:/" + plan.From + " -> sd:/" + plan.To)
                    + (plan.Kind == DisableKind.Sysmodule || plan.Kind == DisableKind.Overlay ? " (takes effect after rebooting the Switch)." : ".");
                log(res.Message);
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Message = "Could not " + verb + " " + r.Component + ": " + ex.Message;
                log(res.Message);
            }
            return res;
        }

        static string NewRowPath(ComponentRow r, DisablePlan plan)
        {
            if (plan.Kind == DisableKind.Sysmodule) return r.SwitchPath;
            if (plan.Kind == DisableKind.Homebrew)
            {
                string rest = plan.Reason;
                string baseDir = plan.Disable ? HomebrewDisabledDir : "switch";
                return rest.Length > 0 ? baseDir + "/" + rest : r.SwitchPath;
            }
            return plan.To;
        }

        // Scanner post-pass: rows for items disabled by the user show "Disabled".
        public static void ApplyDisabledStatuses(List<ComponentRow> rows, ScanResult scan)
        {
            if (rows == null || scan == null) return;
            var disabledPaths = new HashSet<string>(scan.Components.Where(c => c != null && c.DisabledByUser).Select(c => c.Path ?? ""), StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (row == null) continue;
                bool dis = row.IsDisabled || disabledPaths.Contains(row.SwitchPath ?? "");
                if (!dis && row.Category == "Sysmodule")
                {
                    string p = FirstPath(row.SwitchPath);
                    if (p.StartsWith("atmosphere/contents/", StringComparison.OrdinalIgnoreCase) && SwitchScanner.SysmoduleFlagDisabled(scan.Fs, p)) dis = true;
                }
                if (!dis) continue;
                MarkDisabled(row);
            }
        }

        public static void MarkDisabled(ComponentRow row)
        {
            row.IsDisabled = true;
            row.Installed = "Disabled";
            row.Status = DisabledStatus;
            row.StatusKind = "disabled";
            if (string.IsNullOrEmpty(row.Compat) || row.Compat == "—") row.Compat = "Disabled — click Enable to turn it back on";
        }
    }

    // v1.4.12: linked-source status rule.
    //  - Unlinked installed mod (no GameBanana link / no GitHub or custom source): "Installed".
    //  - Linked mod with no newer update detected: "Up to date" ("Bundle up to date" for bundles).
    //  - Linked mod with a newer update: "Update available" (unchanged).
    public static class LinkedStatusRule
    {
        public static bool IsLinked(ComponentRow r)
        {
            if (r == null) return false;
            if (r.IsCosmeticMod) return !string.IsNullOrEmpty(r.GameBananaId);
            if (!string.IsNullOrEmpty(r.GameBananaId)) return true;   // v1.4.14: Smash plugin linked to GameBanana
            if (!string.IsNullOrEmpty(r.Repo)) return true;
            try { var e = SourceLinks.ResolveRow(r); if (e != null && !e.Unlinked && (e.Repo.Length > 0 || e.DirectUrl.Length > 0)) return true; } catch { }
            return false;
        }

        static bool IsUnknownish(string st)
        {
            st = (st ?? "").Trim();
            return st.Equals("Installed", StringComparison.OrdinalIgnoreCase) || st.StartsWith("Installed (", StringComparison.OrdinalIgnoreCase)
                || st.Equals("Installed (local)", StringComparison.OrdinalIgnoreCase)
                || st.Equals("Bundled / Custom", StringComparison.OrdinalIgnoreCase) || st.Equals("Custom / Local", StringComparison.OrdinalIgnoreCase);
        }

        public static void ApplyToRow(ComponentRow r)
        {
            if (r == null) return;
            if (DisableToggle.IsDisabledRow(r)) return;
            if ((r.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase)) return;
            string st = (r.Status ?? "").Trim();
            if (st.StartsWith("Updated", StringComparison.OrdinalIgnoreCase) || st.StartsWith("Bundle updated", StringComparison.OrdinalIgnoreCase)) return;
            if (r.StatusKind == "update" || r.StatusKind == "error" || r.StatusKind == "checking") return;
            bool linked = IsLinked(r);
            if (!linked)
            {
                if (st.Equals("Bundled / Custom", StringComparison.OrdinalIgnoreCase) || st.Equals("Custom / Local", StringComparison.OrdinalIgnoreCase))
                {
                    r.Status = "Installed"; r.StatusKind = "ok";
                }
                return;
            }
            if (IsUnknownish(st))
            {
                bool bundle = false;
                if (!r.IsCosmeticMod) { try { var e = SourceLinks.ResolveRow(r); bundle = e != null && e.Managed && !e.Unlinked && e.IsBundle; } catch { } }
                r.Status = bundle ? SourceLinks.BundleUpToDate : (r.IsCosmeticMod ? "Up to date (GameBanana)" : "Up to date");
                r.StatusKind = "ok";
            }
        }

        public static void Apply(List<ComponentRow> rows)
        {
            if (rows == null) return;
            foreach (var r in rows) { try { ApplyToRow(r); } catch { } }
        }
    }
}
