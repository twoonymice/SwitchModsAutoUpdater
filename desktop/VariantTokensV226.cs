
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    // v2.2.6 / v2.2.22: variant / edition words tell versions of the same mod apart (Omega vs Alpha, v2, c05, final...).
    public static class VariantTokensV226
    {
        static readonly HashSet<string> Greek = new HashSet<string> { "alpha", "beta", "gamma", "delta", "epsilon", "zeta", "omega", "sigma", "theta", "lambda" };
        static readonly HashSet<string> Edition = new HashSet<string> { "final", "lite", "hd", "remastered", "remaster", "dark", "light", "dx", "deluxe", "redux", "plus", "pro", "ultra", "classic", "retro", "legacy", "alt", "alternate", "redirection", "standalone", "wifi", "hazardless", "bar", "nobar" };
        static readonly HashSet<string> Colors = new HashSet<string> { "red", "blue", "cyan", "white", "black", "green", "yellow", "purple", "pink", "orange", "gold", "silver", "grey", "gray", "teal", "violet", "magenta", "crimson", "emerald" };
        public const int ConflictCap = 45;
        public const int MissingCap = 84;
        public const int NonExactCap = 96;

        static bool IsVariantWord(string w)
        {
            return Greek.Contains(w) || Edition.Contains(w) || Colors.Contains(w) || IsSlot(w) || Regex.IsMatch(w, @"^v\d+(?:\.\d+)*$");
        }

        // Returns variant tokens of a title. Parenthesized / bracketed version, edition, Greek, color and slot tokens count;
        // target names ("(Piranha Plant)", "(over Mario Galaxy)") and series/subtitle tags ("(Dragon Ball)") do not cause false conflicts.
        public static HashSet<string> Of(string title, IEnumerable<string> targetNames)
        {
            var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(title)) return res;
            string s = title.ToLowerInvariant().Replace('_', ' ');
            var targets = (targetNames ?? new string[0]).Select(t => Regex.Replace((t ?? "").ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim()).Where(t => t.Length > 0).ToList();
            foreach (Match m in Regex.Matches(s, @"\(([^)]*)\)|\[([^\]]*)\]|\{([^}]*)\}"))
            {
                string inner = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                string norm = Regex.Replace(inner, @"[^a-z0-9.]+", " ").Trim();
                if (norm.Length == 0) continue;
                string noOver = norm.StartsWith("over ") ? norm.Substring(5).Trim() : norm;
                if (targets.Any(t => t == norm || t.Replace(" ", "") == norm.Replace(" ", "") || t == noOver || t.Replace(" ", "") == noOver.Replace(" ", ""))) continue;
                foreach (Match vm in Regex.Matches(norm, @"(?<![a-z0-9])(?:v|ver\.?|version)\s*\.?\s*(\d+(?:\.\d+)*)(?![a-z])"))
                    res.Add("v" + TrimVer(vm.Groups[1].Value));
                string stripped = Regex.Replace(norm, @"(?<![a-z0-9])(?:v|ver\.?|version)\s*\.?\s*\d+(?:\.\d+)*(?![a-z])", " ");
                foreach (string w in Regex.Split(stripped, @"[^a-z0-9]+").Where(x => x.Length > 0))
                {
                    string cw = Canon(w);
                    if (IsVariantWord(cw)) res.Add(cw);
                }
            }
            string outside = Regex.Replace(s, @"\([^)]*\)|\[[^\]]*\]|\{[^}]*\}", " ");
            foreach (Match m in Regex.Matches(outside, @"(?<![a-z0-9])(?:v|ver\.?|version)\s*\.?\s*(\d+(?:\.\d+)*)(?![a-z])")) res.Add("v" + TrimVer(m.Groups[1].Value));
            foreach (Match m in Regex.Matches(outside, @"(?<![a-z0-9.])(\d+\.\d+)(?![a-z0-9])")) res.Add("v" + TrimVer(m.Groups[1].Value));
            var words = Regex.Split(outside, @"[^a-z0-9]+").Where(w => w.Length > 0).ToList();
            for (int i = 0; i < words.Count; i++)
            {
                string w = words[i];
                if (Greek.Contains(w)) res.Add(w);
                else if (Edition.Contains(w) && !(w == "final" && i + 1 < words.Count && words[i + 1] == "smash")) res.Add(Canon(w));
                else if (Regex.IsMatch(w, @"^c\d{2}$")) res.Add(w);
                else if ((w == "v" || w == "ver") && i + 1 < words.Count && Regex.IsMatch(words[i + 1], @"^\d+$")) res.Add("v" + words[i + 1]);
            }
            return res;
        }

        // v2.2.22: extract version/edition tokens from a candidate's GameBanana upload filenames (e.g. king_kai_s_planet_v2_..., tabuu_s_residence_final.rar).
        public static HashSet<string> OfUploads(GbModProfile profile, IEnumerable<string> targetNames)
        {
            var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (profile == null || profile.Files == null) return res;
            foreach (var f in profile.Files)
            {
                string fn = Regex.Replace(f.FileName ?? "", @"\.(zip|rar|7z)$", "", RegexOptions.IgnoreCase);
                fn = Regex.Replace(fn, @"_[0-9a-f]{5}$", "", RegexOptions.IgnoreCase);
                foreach (var t in Of(fn, targetNames)) res.Add(t);
            }
            return res;
        }

        static bool IsSlot(string w) { return Regex.IsMatch(w, @"^c\d{2}$"); }

        static string Canon(string w) { return w == "remaster" ? "remastered" : w; }
        static string TrimVer(string v) { return Regex.Replace(v, @"(\.0)+$", ""); }

        // 0 = compatible, 1 = candidate lacks a variant the mod has, 2 = both have variants that conflict.
        public static int Compare(HashSet<string> mod, HashSet<string> cand)
        {
            var ms = mod.Where(IsSlot).ToList();
            var cs = cand.Where(IsSlot).ToList();
            var mv = mod.Where(m => !IsSlot(m)).ToList();
            var cv = cand.Where(c => !IsSlot(c)).ToList();
            int r = 0;
            if (ms.Count > 0 && cs.Count > 0 && !ms.Any(m => cs.Contains(m))) r = 2;   // different slots
            if (mv.Count > 0 && cv.Count > 0)
            {
                if (mv.Any(m => !cv.Contains(m)) && cv.Any(c => !mv.Contains(c))) return 2;
                if (!mv.All(m => cv.Contains(m))) r = Math.Max(r, 1);
            }
            else if (mv.Count > 0) r = Math.Max(r, 1);   // candidate lacks a variant the mod has
            return r;
        }

        public static bool SameVariantTitle(string a, string b)
        {
            string na = Regex.Replace((a ?? "").ToLowerInvariant().Replace("&", " and "), @"[^a-z0-9]+", " ").Trim();
            string nb = Regex.Replace((b ?? "").ToLowerInvariant().Replace("&", " and "), @"[^a-z0-9]+", " ").Trim();
            return na.Length > 0 && na.Replace(" ", "") == nb.Replace(" ", "");
        }
    }
}
