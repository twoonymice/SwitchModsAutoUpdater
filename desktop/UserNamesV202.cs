// v2.0.2: real Switch profile nicknames for the ARCropolis user profiles.
// SwitchUpdater.ovl can read the Switch user nicknames from Horizon OS and save them to
// sd:/ultimate/autoupdater/user_names.json as a flat JSON object:
//   { "<uid_part1>/<uid_part2>": "MoonySB", ... }
// where "<uid_part1>/<uid_part2>" is the ARCropolis user config folder under ultimate/arcropolis/config/.
// Keys are matched case-insensitively. A UID without an entry is shown as "User 1", "User 2", ... numbered
// deterministically by UID folder order (case-insensitive), so "User 1" never changes when files are modified.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class UserNamesV202
    {
        public const string RelPath = "ultimate/autoupdater/user_names.json";
        static readonly object gate = new object();
        static Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string LoadedFromV202 = "";

        // "<uid_part1>/<uid_part2>" for an ARCropolis user config dir (decimal UID strings; lower-case, trimmed, forward slashes).
        public static string UidKeyV202(string dir)
        {
            string d = (dir ?? "").Replace('\\', '/').Trim('/');
            if (d.StartsWith("sd:/", StringComparison.OrdinalIgnoreCase)) d = d.Substring(4);
            string prefix = ArcPresetReader.ConfigRootRel + "/";
            if (d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) d = d.Substring(prefix.Length);
            // ARCropolis names user folders with plain decimal u64 strings ("<decimal uid[0]>/<decimal uid[1]>"),
            // so keys are compared as the exact folder pair text (trimmed), never parsed or reformatted.
            var parts = d.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
            if (parts.Length >= 2) d = parts[parts.Length - 2] + "/" + parts[parts.Length - 1];
            return d.ToLowerInvariant();
        }

        static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s ?? "";
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch != '\\' || i + 1 >= s.Length) { sb.Append(ch); continue; }
                char n = s[++i];
                if (n == 'u' && i + 4 < s.Length)
                {
                    int code;
                    if (int.TryParse(s.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out code))
                    { sb.Append((char)code); i += 4; continue; }
                }
                if (n == 'n') sb.Append(' ');
                else if (n == 't') sb.Append(' ');
                else if (n == 'r') { }
                else sb.Append(n);
            }
            return sb.ToString();
        }

        // Parses a flat JSON object of string -> string. Unknown shapes are ignored.
        public static Dictionary<string, string> ParseV202(string json)
        {
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(json)) return res;
            json = json.TrimStart('\uFEFF');
            foreach (Match m in Regex.Matches(json, "\"((?:[^\"\\\\]|\\\\.)*?)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*?)\""))
            {
                string key = UidKeyV202(Unescape(m.Groups[1].Value).Trim());
                string val = Regex.Replace(Unescape(m.Groups[2].Value), "\\s+", " ").Trim();
                if (key.Length == 0 || val.Length == 0) continue;
                if (val.Length > 32) val = val.Substring(0, 32);
                res[key] = val;
            }
            return res;
        }

        // Reads user_names.json from the active target (SD card, Wi-Fi FTP or emulator virtual SD). Missing file = no names.
        public static void LoadFromV202(ISwitchFs fs)
        {
            var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string from = "";
            try
            {
                var usbV210 = fs as UsbBridgeFsV210;   // v2.1.0: live nicknames over the USB Bridge
                if (usbV210 != null)
                {
                    byte[] live = usbV210.Client.LastUsers;
                    if (live == null) { try { usbV210.Client.SyncUsers(); live = usbV210.Client.LastUsers; } catch { } }
                    if (live != null) parsed = ParseV202(Encoding.UTF8.GetString(live));
                    if (parsed.Count > 0) { lock (gate) { names = parsed; LoadedFromV202 = fs.Describe(); } return; }
                }
                if (fs != null && fs.Exists(RelPath))
                {
                    byte[] b = fs.ReadBytes(RelPath, 256 * 1024);
                    if (b != null) { parsed = ParseV202(Encoding.UTF8.GetString(b)); from = fs.Describe() ?? ""; }
                }
            }
            catch { parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
            lock (gate) { names = parsed; LoadedFromV202 = from; }
        }

        public static void SetLiveV210(Dictionary<string, string> n, string from)
        {
            lock (gate) { names = n ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); LoadedFromV202 = from ?? ""; }
        }

        public static void SetForTestV202(Dictionary<string, string> n)
        {
            lock (gate) { names = n ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
        }

        public static string NicknameForV202(string dir)
        {
            string key = UidKeyV202(dir), v;
            lock (gate) { return names.TryGetValue(key, out v) ? v : ""; }
        }

        public static int CountV202 { get { lock (gate) { return names.Count; } } }

        // Assigns UserNumberV202 (UID folder order) and UserLabelV202 (nickname, else "User N") to every choice.
        public static void ApplyV202(List<ArcWorkspaceChoice> choices)
        {
            if (choices == null) return;
            var dirs = choices.Where(c => c != null && !string.IsNullOrEmpty(c.Dir)).Select(c => c.Dir)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => UidKeyV202(d), StringComparer.OrdinalIgnoreCase).ThenBy(d => d, StringComparer.Ordinal).ToList();
            var num = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dirs.Count; i++) num[dirs[i]] = i + 1;
            foreach (var c in choices)
            {
                if (c == null) continue;
                int n;
                c.UserNumberV202 = !string.IsNullOrEmpty(c.Dir) && num.TryGetValue(c.Dir, out n) ? n : 1;
                string nick = NicknameForV202(c.Dir);
                c.NicknameV202 = nick;
                c.UserLabelV202 = nick.Length > 0 ? nick : "User " + c.UserNumberV202;
            }
        }

        // Label for one ARCropolis user folder outside a choice list (e.g. the New Workspace profile dropdown).
        public static string UserLabelForV202(string dir, IEnumerable<ArcWorkspaceChoice> choices)
        {
            var hit = (choices ?? new ArcWorkspaceChoice[0]).FirstOrDefault(c => c != null && string.Equals(c.Dir, dir, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(c.UserLabelV202));
            if (hit != null) return hit.UserLabelV202;
            string nick = NicknameForV202(dir);
            return nick.Length > 0 ? nick : "User 1";
        }
    }
}
