
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    // v2.2.6: variant / edition words tell versions of the same mod apart (Omega vs Alpha, v2, c05...).
    public static class VariantTokensV226
    {
        static readonly HashSet<string> Greek = new HashSet<string> { "alpha", "beta", "gamma", "delta", "epsilon", "zeta", "omega", "sigma", "theta", "lambda" };
        static readonly HashSet<string> Edition = new HashSet<string> { "final", "lite", "hd", "remastered", "remaster", "dark", "light", "dx" };
        public const int ConflictCap = 45;
        public const int MissingCap = 84;
        public const int NonExactCap = 96;

        // Returns variant tokens of a title. Parenthesized / bracketed words count, except a lone target name such as "(Piranha Plant)".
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
                if (targets.Any(t => t == norm || t.Replace(" ", "") == norm.Replace(" ", ""))) continue;
                foreach (string w in norm.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    if (w != "mode" && w != "edition" && w != "version" && w != "the" && w != "over") res.Add(Canon(w));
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
