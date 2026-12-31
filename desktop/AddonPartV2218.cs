// v2.2.18 (Eric): add-on / partial folders (for example "E.M.M.I. Ridley effects") that are one part of a
// main mod. They belong to the main mod's GameBanana page, often as a separate upload or subfolder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class AddonPartV2218
    {
        static readonly string[] PartWords = { "effects", "effect", "sfx", "ui", "css", "icons", "icon", "voice", "voices", "sound", "sounds", "music", "portrait", "portraits", "addon", "add-on", "extra", "extras", "part" };

        public static string Norm(string s)
        {
            s = (s ?? "").ToLowerInvariant();
            s = Regex.Replace(s, @"\(?c\d\d\)?|\bc\d\d\b", " ");
            s = Regex.Replace(s, "[^a-z0-9]+", " ").Trim();
            return Regex.Replace(s, @"\s+", " ");
        }

        // "e m m i ridley effects" -> base "e m m i ridley", part "effects". Empty part when not an add-on name.
        public static string PartOf(string folder)
        {
            string n = Norm(folder);
            foreach (var w in PartWords)
            {
                string ww = Norm(w);
                if (n.EndsWith(" " + ww) && n.Length > ww.Length + 2) return ww;
            }
            return "";
        }

        public static string BaseOf(string folder)
        {
            string n = Norm(folder);
            string p = PartOf(folder);
            if (p.Length == 0) return n;
            return n.Substring(0, n.Length - p.Length).Trim();
        }

        static string Compact(string s) { return Norm(s).Replace(" ", ""); }

        // True when the candidate page has an upload or top-level folder for this add-on part.
        public static bool PageHasPart(string modId, string folder)
        {
            if (string.IsNullOrEmpty(modId) || PartOf(folder).Length == 0) return false;
            string want = Compact(folder);
            string baseName = Compact(BaseOf(folder));
            try
            {
                var me = SkinIndexV228.EnsureRaw(modId);
                if (me == null || me.Uploads == null) return false;
                foreach (var u in me.Uploads)
                {
                    if (u == null) continue;
                    string un = Compact(Path.GetFileNameWithoutExtension(u.Name ?? ""));
                    if (un.Length > 0 && (un == want || (un.Contains(baseName) && un.Contains(Compact(PartOf(folder)))))) return true;
                    if (u.Raw == null) continue;
                    foreach (var raw in u.Raw)
                    {
                        if (string.IsNullOrEmpty(raw)) continue;
                        string p = raw.Replace('\\', '/');
                        int slash = p.IndexOf('/');
                        if (slash <= 0) continue;
                        string top = Compact(p.Substring(0, slash));
                        if (top == want || (top.Contains(baseName) && top.Contains(Compact(PartOf(folder))))) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        // Two installed folder names are parts of the same mod when their base names agree and at least one is an add-on part,
        // or when one name is the other plus extra words.
        public static bool RelatedNames(string a, string b)
        {
            string na = Norm(a), nb = Norm(b);
            if (na.Length == 0 || nb.Length == 0 || na == nb) return na == nb && na.Length > 0 && PartOf(a).Length > 0;
            string ba = BaseOf(a), bb = BaseOf(b);
            if (ba.Length < 3 || bb.Length < 3) return false;
            if (ba == bb) return true;
            if (PartOf(a).Length > 0 && (nb == ba || nb.StartsWith(ba + " ") || ba.StartsWith(nb + " "))) return true;
            if (PartOf(b).Length > 0 && (na == bb || na.StartsWith(bb + " ") || bb.StartsWith(na + " "))) return true;
            return false;
        }

        // Deep Scan: link an add-on folder to the page that carries that part.
        public static List<RankedCandidateV2200> ApplyToScan(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || ranked == null || ranked.Count == 0) return ranked;
            string folder = h.Folder.Length > 0 ? h.Folder : h.Display;
            if (PartOf(folder).Length == 0) return ranked;
            if (SkinFileMatchV226.ListsHookForTest != null && PageHookForTest == null) return ranked;

            // A sibling main mod that is already linked tells us the page.
            string siblingId = SiblingLinkedId(h, folder);

            RankedCandidateV2200 best = null;
            foreach (var c in ranked)
            {
                if (c.Gb == null) continue;
                bool has = PageHookForTest != null ? PageHookForTest(c.Gb.ModId, folder) : PageHasPart(c.Gb.ModId, folder);
                if (!has && siblingId.Length > 0 && c.Gb.ModId == siblingId) has = true;
                if (!has) continue;
                if (best == null || c.Gb.ModId == siblingId) best = c;
                if (best.Gb.ModId == siblingId) break;
            }
            if (best == null) return ranked;
            if (best.Confidence < 100 || !best.HintText.Contains("checksums"))
            {
                best.Confidence = Math.Max(best.Confidence, 97);
            }
            best.Order = Math.Max(best.Order, 400);
            string hint = "add-on part of this mod's page ✓";
            if (!best.Hints.Contains(hint)) best.Hints.Insert(0, hint);
            best.Gb.HintsV2200 = best.HintText;
            foreach (var c in ranked)
            {
                if (c == best) continue;
                bool has = PageHookForTest != null ? PageHookForTest(c.Gb.ModId, folder) : PageHasPart(c.Gb.ModId, folder);
                if (has) continue;
                if (c.Confidence >= best.Confidence)
                {
                    c.Confidence = best.Confidence - 3;
                    c.Order = Math.Min(c.Order, c.Confidence);
                    c.Gb.HintsV2200 = c.HintText;
                }
                else c.Order = Math.Min(c.Order, best.Order - 1);
            }
            return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
        }

        public static Func<string, string, bool> PageHookForTest;
        public static Func<List<KeyValuePair<string, string>>> MappingsHookForTest;   // folder -> mod id

        static string SiblingLinkedId(ScanHintsV2200 h, string folder)
        {
            try
            {
                var maps = new List<KeyValuePair<string, string>>();
                if (MappingsHookForTest != null) maps = MappingsHookForTest();
                else
                    foreach (var kv in GameBananaClient.LoadMappings())
                        if (kv.Value != null) maps.Add(new KeyValuePair<string, string>(kv.Key, kv.Value.ModId ?? ""));
                string baseName = BaseOf(folder);
                foreach (var kv in maps)
                {
                    if (string.Equals(kv.Key, folder, StringComparison.OrdinalIgnoreCase)) continue;
                    if (BaseOf(kv.Key) == baseName && kv.Value.Length > 0) return kv.Value;
                }
            }
            catch { }
            return "";
        }
    }
}
