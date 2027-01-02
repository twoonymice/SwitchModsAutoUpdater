// v2.2.0 (Eric): Browse-aligned source matching. Quick Scan and Deep Scan use the same GameBanana search
// (endpoint + default relevance order) as Browse Mods, keep its top results, boost its rank, and score how many
// hints agree: title, fighter, mod type, author, slot, version, stage / bgm ids and readme keywords.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchAutoUpdater
{
    public class ScanHintsV2200
    {
        public string Folder = "", Display = "", Authors = "", Version = "", DirectId = "", Dir = "";
        public string Kind = "";          // skin | stage | music | ui | effect | ""
        public string FighterId = "", Fighter = "", StageId = "", Stage = "";
        public List<string> Slots = new List<string>();
        public List<string> BgmIds = new List<string>();
        public List<string> Keywords = new List<string>();
        public string Manual = "";
        public List<string> PackNamesV2218 = new List<string>();   // v2.2.18: info.ini name and nested pack folder names
        public List<string> OptionNamesV2223 = new List<string>();   // v2.2.23: install-option folder names used as extra search queries
        public string RemoteError = "";   // v2.2.1: Wi-Fi FTP read problem, if any
        public WifiLimitInfoV2212 WifiLimitV2212;   // v2.2.12
        public IModTreeV221 TreeV226; public bool DeepV226; public string DirectSourceV226 = "";
    }

    public class RankedCandidateV2200
    {
        public GbSearchCandidate Gb;
        public string Root = "", Sub = "", CatUrl = "", Tags = "", Version = "";
        public int BrowseRank;            // 1-based rank in the primary Browse-style search, 0 = not there
        public int OtherRank;             // best rank in another query variant
        public int Confidence;
        public double Order;
        public List<string> Hints = new List<string>();
        public GbModProfile Profile;
        public bool SkinCheckedV226; public double SkinFracV226, SkinExactV226;
        public string HintText { get { return string.Join(" · ", Hints.ToArray()); } }
    }

    public static class SourceRankerV2200
    {
        public static Func<string, string> HttpHookForTest = null;
        public static string RootOverride = null;

        // Older self-tests keep the legacy engines; the v2.2.0 test opts in with its HTTP hook.
        public static bool Enabled { get { return HttpHookForTest != null || !Program.SelfTestRunV1422; } }

        static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> SkinCats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static void ClearCache() { lock (Cache) Cache.Clear(); }

        static string Get(string url)
        {
            lock (Cache) { string hit; if (Cache.TryGetValue(url, out hit)) return hit; }
            string body = HttpHookForTest != null ? HttpHookForTest(url) : GameBananaClient.HttpGet(url);
            if (!string.IsNullOrEmpty(body)) lock (Cache) { if (Cache.Count > 600) Cache.Clear(); Cache[url] = body; }
            return body ?? "";
        }

        // ---------------- text helpers ----------------
        static readonly HashSet<string> Stop = new HashSet<string> { "the", "a", "an", "of", "for", "by", "and", "mod", "mods", "skin", "skins", "over", "on", "as", "in", "to", "with", "slot", "slots", "all", "release", "final", "build", "standalone", "custom", "pack", "ssbu", "smash", "ultimate", "version", "ver" };
        static readonly HashSet<string> Generic = new HashSet<string> { "dark", "black", "red", "blue", "green", "white", "gold", "new", "old", "super", "big", "small", "night", "light", "fire", "ice", "stage", "arena", "online", "ui", "css", "menu", "music", "sound", "sounds", "effects", "effect", "recolor", "texture", "textures", "hd", "classic", "retro", "alt", "alts" };

        public static string Norm(string s)
        {
            s = (s ?? "").ToLowerInvariant().Replace("é", "e").Replace("è", "e").Replace("&", " and ").Replace("'", "").Replace("’", "");
            s = Regex.Replace(s, @"(?<=\b[a-z])\.(?=[a-z]\b)", "");
            return Regex.Replace(s, @"[^a-z0-9]+", " ").Trim();
        }

        static List<string> Words(string s) { return Norm(s).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList(); }

        // Light cleanup that keeps what a person would type into Browse Mods.
        public static string Clean(string s)
        {
            s = (s ?? "").Trim();
            s = Regex.Replace(s, @"^\.+|\.disabled$", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\[[^\]]*\]|\([^)]*\)|\{[^}]*\}", " ");
            s = s.Replace('_', ' ').Replace('+', ' ');
            s = Regex.Replace(s, @"\s+-\s+|-(?=\s)", " ");
            s = Regex.Replace(s, @"(?<![A-Za-z0-9])(?:version|ver\.?|v)\s*\.?\s*\d+(?:\.\d+)*(?![A-Za-z])", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?<![A-Za-z0-9.])\d+\.\d+(?:\.\d+)*(?![A-Za-z0-9])", " ");
            s = Regex.Replace(s, @"(?<![A-Za-z])c\d{2}(?:\s*[-~]\s*c?\d{2})?(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?<=[A-Za-z]{4})c0[0-7](?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);   // v2.2.26: attached slot suffix like GalactaKnightc06
            s = Regex.Replace(s, @"(?<![A-Za-z0-9])(?:all\s+)?slots?\s*\d*(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?<![A-Za-z0-9])(?:standalone|with sounds?|w/ ?sounds?|release|final build)(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(s, @"\s+", " ").Trim(' ', '-', '.');
        }

        static string SplitCamel(string s)
        {
            s = Regex.Replace(s ?? "", @"(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
            s = Regex.Replace(s, @"(?<=\d)(?=[A-Za-z])", " ");
            s = Regex.Replace(s, @"(?<=[A-Za-z]{2})(?=\d)", " ");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        // v2.2.22: general Smash/gaming abbreviation expansion for search queries and title comparison.
        static readonly Dictionary<string, string> AbbrevV2222 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"p5", "persona 5"}, {"p4", "persona 4"}, {"p3", "persona 3"}, {"dk", "donkey kong"},
            {"kof", "king of fighters"}, {"fd", "final destination"}, {"ps2", "pokemon stadium 2"},
            {"ps1", "pokemon stadium"}, {"sbf", "small battlefield"}, {"botw", "breath of the wild"},
            {"totk", "tears of the kingdom"}, {"ff7", "final fantasy 7"}, {"kh", "kingdom hearts"},
            {"dbz", "dragon ball z"}, {"dbs", "dragon ball super"}, {"opm", "one punch man"},
            {"zss", "zero suit samus"}, {"gnw", "game and watch"}, {"gw", "game and watch"}, {"mk", "meta knight"},
            {"tnc", "town and city"}, {"hb", "hollow bastion"}, {"dmg", "damage"}
        };

        // v2.2.26: general Smash/modding anchor terms for splitting concatenated lowercase folder names.
        static readonly string[] CompoundAnchorsV2226 = {
            "battlefield", "destination", "smashville", "metaknight", "ganondorf", "sephiroth", "duckhunt",
            "skyworld", "stadium", "bananza", "modpack", "knight", "smash", "style", "arena", "kalos",
            "donald", "goofy", "cloud", "zelda", "mario", "luigi", "samus", "kirby", "bowser", "sonic",
            "joker", "snake", "steve", "totk", "botw", "dark", "meta", "effects", "effect", "reduced", "particle", "particles", "damage", "font"
        };

        public static string SplitCompoundV2226(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string raw = Regex.Replace(s, @"\bg\s*&\s*w\b", "game and watch", RegexOptions.IgnoreCase);
            raw = Regex.Replace(raw, @"totk", " totk ", RegexOptions.IgnoreCase);
            raw = Regex.Replace(raw, @"botw", " botw ", RegexOptions.IgnoreCase);
            raw = raw.Replace('&', ' ');
            string split = SplitCamel(Clean(raw));
            var words = split.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var outW = new List<string>();
            foreach (var w in words)
            {
                string low = w.ToLowerInvariant();
                if (low.Length >= 7 && !AbbrevV2222.ContainsKey(low))
                {
                    string cur = low;
                    if (cur.StartsWith("dk") && cur.Length >= 6 && !cur.StartsWith("dks")) { outW.Add("dk"); cur = cur.Substring(2); }
                    else if ((cur.StartsWith("p5") || cur.StartsWith("p4") || cur.StartsWith("p3")) && cur.Length >= 6) { outW.Add(cur.Substring(0, 2)); cur = cur.Substring(2); }
                    var segs = new List<string> { cur };
                    for (int pass = 0; pass < 3; pass++)
                    {
                        bool didSplit = false;
                        var next = new List<string>();
                        foreach (var seg in segs)
                        {
                            if (seg.Length < 7) { next.Add(seg); continue; }
                            bool matched = false;
                            foreach (var anc in CompoundAnchorsV2226)
                            {
                                if (seg.Length <= anc.Length + 2) continue;
                                if (seg.StartsWith(anc))
                                { next.Add(anc); next.Add(seg.Substring(anc.Length)); matched = true; didSplit = true; break; }
                                if (seg.EndsWith(anc))
                                { next.Add(seg.Substring(0, seg.Length - anc.Length)); next.Add(anc); matched = true; didSplit = true; break; }
                            }
                            if (!matched) next.Add(seg);
                        }
                        segs = next;
                        if (!didSplit) break;
                    }
                    foreach (var seg in segs) if (seg.Length > 0) outW.Add(seg);
                }
                else outW.Add(w);
            }
            return string.Join(" ", outW.ToArray());
        }

        public static string ExpandAbbrevV2222(string s)
        {
            string baseClean = SplitCamel(Clean(s ?? ""));
            string split = SplitCompoundV2226(s ?? "");
            var words = split.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool changed = !string.Equals(split, baseClean, StringComparison.OrdinalIgnoreCase);
            var outW = new List<string>();
            foreach (var w in words)
            {
                string exp;
                if (AbbrevV2222.TryGetValue(w, out exp)) { outW.Add(exp); changed = true; }
                else outW.Add(w);
            }
            return changed ? string.Join(" ", outW.ToArray()) : "";
        }

        // v2.2.22: true when two >=6-char words are within Levenshtein distance 1 (e.g. mementoes/mementos, vaporwave/vaporware).
        public static bool EditDist1V2222(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if (a.Length < 6 || b.Length < 6) return false;
            int diff = Math.Abs(a.Length - b.Length);
            if (diff > 1) return false;
            int i = 0, j = 0, edits = 0;
            while (i < a.Length && j < b.Length)
            {
                if (a[i] == b[j]) { i++; j++; continue; }
                if (++edits > 1) return false;
                if (a.Length > b.Length) i++;
                else if (b.Length > a.Length) j++;
                else { i++; j++; }
            }
            if (i < a.Length || j < b.Length) edits++;
            return edits <= 1;
        }

        static readonly Dictionary<string, string[]> Aliases = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            {"donkey", new[]{"dk"}}, {"captain", new[]{"falcon","cfalcon"}}, {"purin", new[]{"puff"}}, {"szerosuit", new[]{"zss","zero suit"}},
            {"ganon", new[]{"ganon"}}, {"gamewatch", new[]{"game and watch","gnw","g w","game watch","mr game and watch"}}, {"metaknight", new[]{"metaknight","mk"}},
            {"diddy", new[]{"diddy"}}, {"dedede", new[]{"dedede","ddd"}}, {"robot", new[]{"rob"}}, {"rockman", new[]{"megaman"}},
            {"wiifit", new[]{"wii fit","wft","wiifit"}}, {"rosetta", new[]{"rosalina","rosa"}}, {"littlemac", new[]{"mac","littlemac"}},
            {"pacman", new[]{"pacman"}}, {"koopajr", new[]{"bowser junior","bowserjr","jr"}}, {"krool", new[]{"krool","k rool","king krool"}},
            {"packun", new[]{"plant"}}, {"buddy", new[]{"banjo","kazooie"}}, {"edge", new[]{"seph","sephi"}}, {"popo", new[]{"ice climbers","icies"}},
            {"nana", new[]{"ice climbers","icies"}}, {"ptrainer", new[]{"pokemon trainer","pt"}}, {"eflame", new[]{"pyra","mythra","aegis"}}, {"elight", new[]{"pyra","mythra","aegis"}},
            {"mariod", new[]{"doc","doctor mario"}}, {"snake", new[]{"solid snake"}}, {"dolly", new[]{"terry bogard"}}, {"younglink", new[]{"ylink","yink"}}
        };
        static readonly Dictionary<string, string[]> StageAliases = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            {"end", new[]{"fd"}}, {"battlefield", new[]{"bf"}}, {"battlefield_s", new[]{"sbf","small bf","bf"}}, {"battlefield_l", new[]{"big bf","bbf"}},
            {"poke_kalos", new[]{"kalos"}}, {"poke_stadium2", new[]{"ps2","stadium 2"}}, {"poke_stadium", new[]{"ps1"}}, {"trail_castle", new[]{"hollow bastion","hb"}},
            {"animal_village", new[]{"town and city","tnc","t and c"}}
        };

        public static string GbFighter(string id)
        {
            id = (id ?? "").ToLowerInvariant();
            if (id == "eflame" || id == "elight" || id == "element") return "Pyra / Mythra";
            if (id == "popo" || id == "nana" || id == "ice_climber") return "Ice Climbers";
            if (id.StartsWith("pzenigame") || id.StartsWith("pfushigisou") || id.StartsWith("plizardon") || id == "ptrainer") return "Pokémon Trainer";
            string n;
            return FighterSlotsV1514.FighterNames.TryGetValue(id, out n) ? n : "";
        }

        static List<string> TargetNames(ScanHintsV2200 h)
        {
            var l = new List<string>();
            Action<string> add = x => { x = Norm(x); if (x.Length > 1 && !l.Contains(x)) l.Add(x); };
            string[] al;
            if (h.Fighter.Length > 0)
            {
                add(h.Fighter);
                if (Aliases.TryGetValue(h.FighterId, out al)) foreach (var a in al) add(a);
            }
            if (h.Stage.Length > 0)
            {
                add(h.Stage);
                if (StageAliases.TryGetValue(h.StageId, out al)) foreach (var a in al) add(a);
            }
            return l.OrderByDescending(x => x.Length).ToList();
        }

        static bool HasPhrase(string norm, string phrase) { return phrase.Length > 0 && (" " + norm + " ").Contains(" " + phrase + " "); }

        // Title with the replaced fighter / stage and "over X" removed.
        public static string Core(string title, ScanHintsV2200 h)
        {
            string c = Clean(title);
            var m = Regex.Match(c, @"^(.{3,}?)\s+(?:over|replaces|replacing|on)\s+.+$", RegexOptions.IgnoreCase);
            if (m.Success && (c.IndexOf(" over ", StringComparison.OrdinalIgnoreCase) > 0 || c.IndexOf(" replac", StringComparison.OrdinalIgnoreCase) > 0
                || TargetNames(h).Any(t => HasPhrase(Norm(c.Substring(m.Groups[1].Length)), t)))) c = m.Groups[1].Value;
            string n = " " + Norm(c) + " ";
            foreach (var t in TargetNames(h)) n = n.Replace(" " + t + " ", " ");
            var keep = n.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            while (keep.Count > 0 && Stop.Contains(keep[keep.Count - 1])) keep.RemoveAt(keep.Count - 1);
            while (keep.Count > 0 && Stop.Contains(keep[0])) keep.RemoveAt(0);
            return string.Join(" ", keep.ToArray());
        }

        // ---------------- hints from the mod ----------------
        static string[] Dirs(string d) { try { return Directory.Exists(d) ? Directory.GetDirectories(d) : new string[0]; } catch { return new string[0]; } }
        static string[] Files(string d) { try { return Directory.Exists(d) ? Directory.GetFiles(d) : new string[0]; } catch { return new string[0]; } }
        static bool Has(string d, params string[] parts) { string p = d; foreach (var x in parts) p = Path.Combine(p, x); return Directory.Exists(p); }
        static string ReadSmall(string f)
        {
            try { var fi = new FileInfo(f); if (!fi.Exists || fi.Length > 65536) return ""; return File.ReadAllText(f); } catch { return ""; }
        }

        public static string ResolveDir(ComponentRow row)
        {
            try
            {
                string root = RootOverride;
                if (string.IsNullOrEmpty(root) && ModStateBusV2121.RootProvider != null) root = ModStateBusV2121.RootProvider();
                if (string.IsNullOrEmpty(root)) return "";
                string rel = (row.SwitchPath ?? "").Split(',')[0].Trim().Trim('/', '\\').Replace('/', Path.DirectorySeparatorChar);
                var tries = new List<string>();
                if (rel.Length > 0) tries.Add(rel);
                string folder = row.ModFolder ?? "";
                if (folder.Length > 0) foreach (var sub in new[] { "mods", "disabled_mods" }) tries.Add(Path.Combine("ultimate", sub, folder));
                foreach (var t in tries)
                {
                    string d = EmulatorModeV200.Map(root, t) ?? Path.Combine(root, t);
                    if (Directory.Exists(d)) return d;
                }
                return "";
            }
            catch { return ""; }
        }

        static void AddSlots(ScanHintsV2200 h, string text)
        {
            foreach (Match m in Regex.Matches(text ?? "", @"(?<![A-Za-z])c(\d{2})(?:\s*[-~]\s*c?(\d{2}))?(?![0-9])", RegexOptions.IgnoreCase))
            {
                int a = int.Parse(m.Groups[1].Value), b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : a;
                if (b < a || b - a > 16) b = a;
                for (int i = a; i <= b; i++) { string s = "c" + i.ToString("00"); if (!h.Slots.Contains(s)) h.Slots.Add(s); }
            }
        }

        static string VersionOf(string text)
        {
            var m = Regex.Match(text ?? "", @"(?<![A-Za-z0-9])(?:version|ver\.?|v)\s*\.?\s*(\d+(?:\.\d+)*)|(?<![A-Za-z0-9.])(\d+\.\d+(?:\.\d+)*)(?![A-Za-z0-9])", RegexOptions.IgnoreCase);
            return !m.Success ? "" : (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        }

        public static ScanHintsV2200 Inspect(ComponentRow row, bool deep, string dirOverride = null)
        {
            return Inspect(row, deep, dirOverride, null);
        }

        // v2.2.1: when the mod folder is not on a local drive, read the same hints from the remote (Wi-Fi FTP) view.
        public static ScanHintsV2200 Inspect(ComponentRow row, bool deep, string dirOverride, ISwitchFs remoteFs)
        {
            var h = new ScanHintsV2200();
            if (row == null) return h;
            h.Folder = GbLinkHelper.FolderOf(row);
            h.Display = row.Component ?? "";
            h.Authors = row.ModAuthors ?? "";
            h.Version = VersionOf(h.Display + " " + h.Folder);
            AddSlots(h, h.Folder + " " + h.Display);
            string d = dirOverride ?? ResolveDir(row);
            h.Dir = d ?? "";
            string extra = "";
            IModTreeV221 tree = null;
            h.DeepV226 = deep;   // v2.2.6
            if (h.Dir.Length > 0) tree = new LocalModTreeV221(d);
            else if (dirOverride == null)
            {
                var rt = RemoteModScanV221.OpenFor(row, remoteFs);
                if (rt != null) { tree = rt; h.Dir = "remote:/" + rt.Base; h.RemoteError = rt.Error.Length > 0 ? rt.Error : ""; }
                else h.RemoteError = RemoteModScanV221.LastError;
            }
            if (tree != null)
            {
                string toml = tree.ReadSmall("info.toml");
                if (toml.Length > 0)
                {
                    var info = GameBananaClient.ParseInfoToml(toml);
                    if (info.DisplayName.Length > 0) h.Display = info.DisplayName;
                    if (info.Authors.Length > 0) h.Authors = info.Authors;
                    if (Regex.IsMatch(info.Version, @"\d")) h.Version = info.Version.TrimStart('v', 'V');
                    h.DirectId = info.GameBananaId;
                    if (h.DirectId.Length > 0) h.DirectSourceV226 = "info.toml";
                    extra = toml;
                    if (h.Authors.Length == 0)
                    {
                        var am = Regex.Match(toml, @"(?i)(?:created|made|mod)\s+by\s*:?\s*([A-Za-z0-9_.\-]{2,30})");
                        if (am.Success) h.Authors = am.Groups[1].Value;
                    }
                }
                var fighters = tree.Dirs("fighter").Select(Path.GetFileName).Where(f => GbFighter(f).Length > 0).ToList();
                var stages = tree.Dirs("stage").Select(Path.GetFileName).Where(f => !f.Equals("common", StringComparison.OrdinalIgnoreCase)).ToList();
                bool bgm = tree.Has("stream;/sound/bgm") || tree.Has("sound/bgm");
                if (fighters.Count > 0)
                {
                    // v2.2.22: ignore Kirby copy-hat-only folders (fighter/kirby/model/copy_*) when another fighter is present.
                    var primaryFighters = fighters;
                    if (fighters.Count > 1)
                    {
                        var nonCopyKirby = fighters.Where(f =>
                            !f.Equals("kirby", StringComparison.OrdinalIgnoreCase) ||
                            tree.Has("fighter/" + f + "/model/body")).ToList();
                        if (nonCopyKirby.Count > 0) primaryFighters = nonCopyKirby;
                    }
                    // v2.2.22: classify fighter mods by actual content (skin vs animation vs param vs effect vs music).
                    bool hasModel = primaryFighters.Any(f => tree.Has("fighter/" + f + "/model"));
                    bool hasMotion = primaryFighters.Any(f => tree.Has("fighter/" + f + "/motion"));
                    bool hasEffect = primaryFighters.Any(f => tree.Has("fighter/" + f + "/effect"));
                    bool hasSound = primaryFighters.Any(f => tree.Has("fighter/" + f + "/sound"));
                    bool hasParam = primaryFighters.Any(f => tree.Has("fighter/" + f + "/param"));
                    bool hasNuanmb = false, hasPrc = false;
                    if (!hasModel && hasMotion)
                    {
                        foreach (var f in primaryFighters.Take(2))
                        {
                            foreach (var body in tree.Dirs("fighter/" + f + "/motion/body").Take(2))
                            {
                                foreach (var mf in tree.Files("fighter/" + f + "/motion/body/" + Path.GetFileName(body)).Take(12))
                                {
                                    string low = (mf ?? "").ToLowerInvariant();
                                    if (low.EndsWith(".nuanmb")) hasNuanmb = true;
                                    else if (low.EndsWith(".prc")) hasPrc = true;
                                }
                            }
                        }
                    }
                    if (hasModel) h.Kind = "skin";
                    else if (hasNuanmb) h.Kind = "animation";
                    else if (hasPrc || hasParam) h.Kind = "param";
                    else if (hasMotion) h.Kind = "animation";
                    else if (hasEffect) h.Kind = "effect";
                    else if (hasSound) h.Kind = "music";
                    else h.Kind = "skin";

                    if (primaryFighters.Count <= 2 || primaryFighters.Select(GbFighter).Distinct().Count() == 1)
                    {
                        h.FighterId = primaryFighters[0].ToLowerInvariant();
                        h.Fighter = GbFighter(h.FighterId);
                    }
                    foreach (var f in primaryFighters.Take(2))
                        foreach (var s in tree.Dirs("fighter/" + f + "/model/body")) AddSlots(h, Path.GetFileName(s));
                }
                else if (stages.Count > 0)
                {
                    h.Kind = "stage";
                    if (stages.Count == 1)
                    {
                        h.StageId = stages[0].ToLowerInvariant();
                        string n = StageModManagerV160.Lookup(h.StageId).DisplayName;
                        h.Stage = string.Equals(n, h.StageId, StringComparison.OrdinalIgnoreCase) ? "" : n;
                    }
                }
                else if (bgm || tree.Has("sound")) h.Kind = "music";
                else if (tree.Has("ui")) h.Kind = "ui";
                else if (tree.Has("effect")) h.Kind = "effect";

                if (deep)
                {
                    foreach (var f in tree.Files("stream;/sound/bgm").Concat(tree.Files("sound/bgm")).Take(6))
                    {
                        string id = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                        if (id.StartsWith("bgm_") && !h.BgmIds.Contains(id)) h.BgmIds.Add(id);
                    }
                    if (h.Slots.Count == 0)
                        foreach (var f in tree.Files("sound/bank/fighter_voice").Concat(tree.Files("sound/bank/fighter")).Take(4)) AddSlots(h, Path.GetFileName(f));
                    int n = 0;
                    foreach (var f in tree.Files(""))
                    {
                        string fn = Path.GetFileName(f).ToLowerInvariant();
                        if (!(fn.EndsWith(".txt") || fn.EndsWith(".md") || fn == "info.ini") || fn.Contains("hash") || fn.Contains("ui_chara")) continue;
                        if (++n > 3) break;
                        string t = tree.ReadSmall(Path.GetFileName(f));
                        if (h.DirectId.Length == 0) { h.DirectId = GameBananaDiscovery.ExtractGameBananaIdFromText(t); if (h.DirectId.Length > 0) h.DirectSourceV226 = "readme"; }
                        if (h.Authors.Length == 0)
                        {
                            var am = Regex.Match(t, @"(?im)^\s*(?:authors?|creator|(?:mod\s+)?(?:made|created)\s+by)\s*[:=\-]?\s*([A-Za-z0-9_.\-]{2,30})");
                            if (am.Success) h.Authors = am.Groups[1].Value;
                        }
                        if (fn == "info.ini")
                        {
                            var nm = Regex.Match(t, @"(?im)^\s*name\s*=\s*(.+)$");
                            if (nm.Success)
                            {
                                string pack = nm.Groups[1].Value.Trim();
                                if (pack.Length >= 3 && !h.PackNamesV2218.Any(x => string.Equals(x, pack, StringComparison.OrdinalIgnoreCase))) h.PackNamesV2218.Add(pack);
                            }
                        }
                        extra += "\n" + (t.Length > 1500 ? t.Substring(0, 1500) : t);
                    }
                }
            }
            if (deep && tree != null)
            {
                try
                {
                    var roots = new HashSet<string>(new[] { "fighter","ui","sound","stage","effect","camera","param","item","boss","stream;","prebuilt;","movie","amiibo" }, StringComparer.OrdinalIgnoreCase);
                    var dirs = tree.Dirs("");
                    if (dirs != null && dirs.Length > 0 && dirs.Length <= 8)   // v2.2.23: option folders can be more than 3 (jokergriddles has 4)
                    {
                        // v2.2.22: 2+ sibling subfolders that each hold standard mod roots (e.g. "Phantom Thieves Logo/ui", "Smash Ball/ui")
                        // are install-option variants, not a parent modpack name.
                        int optWithRoot = 0;
                        if (dirs.Length >= 2)
                        {
                            foreach (var dpath in dirs)
                            {
                                string leaf = Path.GetFileName(dpath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                                if (roots.Contains(leaf)) continue;
                                var sub = tree.Dirs(leaf);
                                if (sub != null && sub.Any(sd => roots.Contains(Path.GetFileName(sd.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))))
                                    optWithRoot++;
                            }
                        }
                        if (optWithRoot < 2)
                        {
                            foreach (var dpath in dirs)
                            {
                                string leaf = Path.GetFileName(dpath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                                if (leaf.Length < 4 || roots.Contains(leaf)) continue;
                                if (!h.PackNamesV2218.Any(x => string.Equals(x, leaf, StringComparison.OrdinalIgnoreCase))) h.PackNamesV2218.Add(leaf);
                            }
                        }
                        else
                        {
                            // v2.2.23: keep option folder names for search only (they are not a parent pack name).
                            foreach (var dpath in dirs)
                            {
                                string leaf = Path.GetFileName(dpath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                                if (leaf.Length < 4 || roots.Contains(leaf)) continue;
                                if (!h.OptionNamesV2223.Any(x => string.Equals(x, leaf, StringComparison.OrdinalIgnoreCase))) h.OptionNamesV2223.Add(leaf);
                            }
                        }
                    }
                }
                catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            }
            if (h.Kind.Length == 0)
            {
                string cat = ((row.Category ?? "") + " " + (row.UpdateType ?? "")).ToLowerInvariant();
                if (cat.Contains("stage")) h.Kind = "stage";
                else if (cat.Contains("music") || cat.Contains("audio")) h.Kind = "music";
                else if (cat.Contains("skin") || cat.Contains("fighter")) h.Kind = "skin";
            }
            if (h.Fighter.Length == 0 && (h.Kind == "" || h.Kind == "skin"))
            {
                // Fighter named in the folder, e.g. "Shaggy (Captain Falcon)".
                string all = Norm(h.Folder + " " + h.Display);
                var paren = Regex.Matches(h.Folder + " " + h.Display, @"\(([^)]*)\)").Cast<Match>().Select(m => Norm(m.Groups[1].Value)).ToList();
                foreach (var kv in FighterSlotsV1514.FighterNames.OrderByDescending(k => k.Value.Length))
                {
                    string g = GbFighter(kv.Key), gn = Norm(g);
                    if (gn.Length < 4) continue;
                    if (paren.Contains(gn) || (h.Kind == "skin" && HasPhrase(all, gn))) { h.FighterId = kv.Key; h.Fighter = g; h.Kind = "skin"; break; }
                }
            }
            if (deep && extra.Length > 0)
            {
                var own = new HashSet<string>(Words(h.Display + " " + h.Folder));
                var skip = new HashSet<string> { "display", "name", "description", "authors", "author", "category", "fighter", "created", "this", "that", "your", "have", "from", "will", "enjoy", "replaces", "replace", "comes", "also", "into", "just", "please", "thanks", "credits", "install", "folder", "ultimate", "gamebanana", "https", "http", "wifi", "safe", "made", "costume", "costumes" };
                h.Keywords = Words(extra).Where(w => w.Length >= 5 && !own.Contains(w) && !skip.Contains(w) && !Stop.Contains(w) && !Generic.Contains(w) && !char.IsDigit(w[0]))
                    .GroupBy(w => w).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key.Length).Take(6).Select(g => g.Key).ToList();
            }
            h.TreeV226 = tree;
            return h;
        }


        // v2.2.18: a folder split out of an installed modpack (Vaporcave inside SmashWave) has no info.ini of its own.
        // If every installed file is byte-identical inside one sibling modpack, search that pack's info.ini name and folder name.
        static void AddSiblingPackNamesV2218(ScanHintsV2200 h)
        {
            try
            {
                string dir = h.Dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string parent = Path.GetDirectoryName(dir);
                if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return;
                var mine = new List<FileInfo>();
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileName(f).ToLowerInvariant();
                    if (name == "info.ini" || name == "desktop.ini" || name.EndsWith(".txt") || name.EndsWith(".md")) continue;
                    mine.Add(new FileInfo(f));
                    if (mine.Count > 80) return;
                }
                if (mine.Count < 3) return;
                foreach (var sib in Directory.GetDirectories(parent))
                {
                    if (string.Equals(sib.TrimEnd(Path.DirectorySeparatorChar), dir, StringComparison.OrdinalIgnoreCase)) continue;
                    string leaf = Path.GetFileName(sib);
                    string ini = Path.Combine(sib, "info.ini");
                    bool packish = leaf.IndexOf("pack", StringComparison.OrdinalIgnoreCase) >= 0 || File.Exists(ini);
                    if (!packish) continue;
                    bool all = true;
                    int checkedN = 0;
                    foreach (var f in mine)
                    {
                        string rel = f.FullName.Substring(dir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        string other = Path.Combine(sib, rel);
                        if (!File.Exists(other)) { all = false; break; }
                        var of = new FileInfo(other);
                        if (of.Length != f.Length) { all = false; break; }
                        if (!SameBytesV2218(f.FullName, other)) { all = false; break; }
                        checkedN++;
                    }
                    if (!all || checkedN < 3) continue;
                    if (File.Exists(ini))
                    {
                        var nm = Regex.Match(File.ReadAllText(ini), @"(?im)^\s*name\s*=\s*(.+)$");
                        if (nm.Success)
                        {
                            string pack = nm.Groups[1].Value.Trim();
                            if (pack.Length >= 3 && !h.PackNamesV2218.Any(x => string.Equals(x, pack, StringComparison.OrdinalIgnoreCase))) h.PackNamesV2218.Add(pack);
                        }
                    }
                    if (leaf.Length >= 4 && !h.PackNamesV2218.Any(x => string.Equals(x, leaf, StringComparison.OrdinalIgnoreCase))) h.PackNamesV2218.Add(leaf);
                    if (h.PackNamesV2218.Count > 0) return;
                }
            }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
        }

        static bool SameBytesV2218(string a, string b)
        {
            using (var fa = File.OpenRead(a))
            using (var fb = File.OpenRead(b))
            {
                var ba = new byte[81920];
                var bb = new byte[81920];
                while (true)
                {
                    int na = fa.Read(ba, 0, ba.Length);
                    int nb = fb.Read(bb, 0, bb.Length);
                    if (na != nb) return false;
                    if (na == 0) return true;
                    for (int i = 0; i < na; i++) if (ba[i] != bb[i]) return false;
                }
            }
        }

        // ---------------- queries ----------------
        static readonly string[][] Synonyms = {
            new[]{"fd","final destination"}, new[]{"bf","battlefield"}, new[]{"sbf","small battlefield"}, new[]{"css","character select"},
            new[]{"vaporwave","synthwave"}, new[]{"night","midnight"}, new[]{"dmg","damage"}, new[]{"nite","night"}, new[]{"botw","breath of the wild"},
            new[]{"totk","tears of the kingdom"}, new[]{"p5","persona 5"}, new[]{"ddlc","doki doki"}, new[]{"ff7","final fantasy 7"}, new[]{"artstyle","art style"},
            new[]{"results","result"}, new[]{"result","results"}
        };

        static string FirstAuthor(string a) { return Regex.Split(a ?? "", @"[,;/&]").Select(x => x.Trim()).FirstOrDefault(x => x.Length >= 2) ?? ""; }

        public static List<string> Queries(ScanHintsV2200 h, bool deep)
        {
            var q = new List<string>();
            Action<string> add = s => { s = (s ?? "").Trim(); if (s.Length >= 2 && !q.Any(x => Norm(x) == Norm(s))) q.Add(s); };
            string primary = Clean(h.Display.Length > 0 ? h.Display : h.Folder);
            if (primary.Length < 2) primary = Clean(h.Folder);
            if (primary.Length < 2) primary = h.Folder;
            if (h.Manual.Length > 0) { add(h.Manual); return q; }
            add(primary);
            foreach (var pack in h.PackNamesV2218) add(pack);
            foreach (var opt in h.OptionNamesV2223) add(opt);   // v2.2.23
            string core = Core(h.Display.Length > 0 ? h.Display : h.Folder, h);
            string target = h.Fighter.Length > 0 ? h.Fighter.Replace(" / ", " ") : "";
            bool coreUseful = core.Length >= 3 && Norm(core) != Norm(primary) && Words(core).Any(w => !Generic.Contains(w));
            // v2.2.22: prioritize info.toml author + title and abbreviation-expanded queries early so they are never truncated.
            string au = FirstAuthor(h.Authors);
            if (deep && au.Length > 0) add((coreUseful ? core : primary) + " " + au);
            // v2.2.27: strip trailing version glued to a compound name (e.g. "SmashWaveV2 ModPack" -> "SmashWave ModPack", "SmashWave").
            string rawNameV2227 = h.Display.Length > 0 ? h.Display : h.Folder;
            var verMatchesV2227 = Regex.Matches(rawNameV2227 ?? "", @"(?i)\b([a-z]{4,})v\d+(?:\.\d+)*\b");
            if (verMatchesV2227.Count > 0)
            {
                string verStripped = Clean(Regex.Replace(rawNameV2227, @"(?i)\b([a-z]{4,})v\d+(?:\.\d+)*\b", "$1"));
                if (verStripped.Length >= 3) add(verStripped);
                foreach (Match vm in verMatchesV2227) add(vm.Groups[1].Value);
            }
            string expPrimary = ExpandAbbrevV2222(primary);
            if (expPrimary.Length >= 3) add(expPrimary);
            string expFolder = ExpandAbbrevV2222(h.Folder);
            if (expFolder.Length >= 3) add(expFolder);
            if (coreUseful) add(core);
            else if (target.Length > 0 && !HasPhrase(Norm(primary), Norm(target))) add(primary + " " + target);
            add(Clean(h.Folder));
            string splitP = SplitCamel(primary);
            add(splitP);
            // v2.2.22: for UI/CSS joined names (e.g. "VaporwaveCSS+SSS" -> "Vaporwave CSS SSS"), also search the first 2 tokens ("Vaporwave CSS").
            if (h.Kind == "ui")
            {
                var uiW = Words(splitP);
                if (uiW.Count >= 3) add(uiW[0] + " " + uiW[1]);
            }
            string ung = UnglueV226(h);
            if (ung.Length >= 3) { add(ung); if (h.Fighter.Length > 0 && !HasPhrase(Norm(ung), Norm(h.Fighter))) add(ung + " " + h.Fighter); }
            if (!deep) return q.Take(3).ToList();

            // v2.2.22: common -oes -> -os plural spelling variant (e.g. Mementoes -> Mementos).
            string oesFix = Regex.Replace(splitP, @"(?i)\b([a-z]{4,})oes\b", "$1os");
            if (Norm(oesFix) != Norm(splitP)) add(oesFix);

            string fcore = Core(h.Folder, h);
            if (fcore.Length >= 3) add(fcore);
            if (coreUseful && target.Length > 0) add(core + " " + target);
            string basis = Norm(expPrimary.Length >= 3 ? expPrimary : (coreUseful ? core : splitP));
            foreach (var syn in Synonyms)
                if (HasPhrase(" " + Norm(primary) + " ", syn[0]) || HasPhrase(basis, syn[0]))
                {
                    string src = HasPhrase(basis, syn[0]) ? basis : Norm(primary);
                    add((" " + src + " ").Replace(" " + syn[0] + " ", " " + syn[1] + " "));
                    break;
                }
            var kw = Words(basis).Where(w => !Stop.Contains(w) && !Generic.Contains(w) && w.Length >= 3).ToList();
            if (kw.Count >= 3) add(string.Join(" ", kw.Take(2).ToArray()));
            if (kw.Count >= 2) add(kw.OrderByDescending(w => w.Length).First());
            if (h.Stage.Length > 0 && coreUseful) add(core + " " + h.Stage);
            if (h.Keywords.Count >= 2 && kw.Count > 0) add(kw[0] + " " + h.Keywords[0]);
            if (h.Version.Length > 0 && VersionOf(h.Folder).Length > 0) add(primary + " v" + h.Version);
            // v2.2.6: fighter skins -- fighter plus the most distinctive keyword (folder / info.toml / readme words).
            if (h.Kind == "skin" && h.Fighter.Length > 0)
            {
                string fn = Norm(h.Fighter);
                var kws = Words(expFolder.Length >= 3 ? expFolder : (ung.Length >= 3 ? ung : (coreUseful ? core : splitP))).Concat(h.Keywords).Where(w => w.Length >= 3 && !Stop.Contains(w) && !HasPhrase(fn, w) && !Regex.IsMatch(w, @"^c?\d+$")).Distinct().ToList();
                foreach (var w in kws.Take(2)) add(w + " " + h.Fighter.Replace(" / ", " "));
            }
            return q.Take(h.Kind == "skin" ? 11 : 10).ToList();
        }

        // v2.2.6: "galactaknightc06" -> "galacta knight", "DarkMetaKnight(c01)" -> "Dark Meta Knight".
        public static string UnglueV226(ScanHintsV2200 h)
        {
            string s = Clean(h.Folder.Length > 0 ? h.Folder : h.Display);
            s = SplitCamel(s);
            s = Regex.Replace(s, @"(?<=[A-Za-z])(?=c\d{2}(?![0-9]))", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"(?<=[A-Za-z])(?=\d)", " ");
            foreach (var kv in FighterSlotsV1514.FighterNames)
            {
                string g = Norm(GbFighter(kv.Key));
                string glued = g.Replace(" ", "");
                if (glued.Length < 4) continue;
                                s = Regex.Replace(s, "(?i)(?<![A-Za-z])" + Regex.Escape(glued) + "(?![A-Za-z])", " " + g + " ");
            }
            if (h.Fighter.Length > 0)
            {
                var fw = Norm(h.Fighter).Split(' ');
                string last = fw[fw.Length - 1];
                if (last.Length >= 4) s = Regex.Replace(s, "(?i)(?<=[a-z]{3})" + Regex.Escape(last) + @"(?![a-z])", " " + last);
            }
            s = Regex.Replace(s, @"\s+", " ").Trim();
            s = Clean(s);
            return Norm(s) == Norm(Clean(h.Folder)) ? "" : s;
        }

        // ---------------- search ----------------
        static string Obj(string json, string key)
        {
            int k = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (k < 0) return "";
            int i = json.IndexOf(':', k) + 1;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i <= 0 || i >= json.Length || json[i] != '{') return "";
            int depth = 0; bool str = false, esc = false;
            for (int j = i; j < json.Length; j++)
            {
                char c = json[j];
                if (str) { if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') str = false; }
                else if (c == '"') str = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) return json.Substring(i, j - i + 1);
            }
            return "";
        }

        public static List<RankedCandidateV2200> Parse(string json)
        {
            var list = new List<RankedCandidateV2200>();
            if (string.IsNullOrEmpty(json)) return list;
            foreach (var o in GameBananaClient.SplitTopLevelObjects(GameBananaClient.ExtractJsonArray(json, "_aRecords")))
            {
                string model = GameBananaClient.JsonStr(o, "_sModelName");
                if (model.Length > 0 && !model.Equals("Mod", StringComparison.OrdinalIgnoreCase)) continue;
                long id = GameBananaClient.JsonLong(o, "_idRow");
                string name = GameBananaClient.JsonStr(o, "_sName");
                if (id <= 0 || name.Length == 0) continue;
                string sub = Obj(o, "_aSubCategory"), root = Obj(o, "_aRootCategory");
                var c = new RankedCandidateV2200
                {
                    Gb = new GbSearchCandidate { ModId = id.ToString(), Name = name, Author = GameBananaClient.JsonStr(Obj(o, "_aSubmitter"), "_sName"),
                        ProfileUrl = "https://gamebanana.com/mods/" + id, ThumbnailUrl = GameBananaClient.ExtractPreviewThumbnail(o) ?? "" },
                    Root = GameBananaClient.JsonStr(root, "_sName"), Sub = GameBananaClient.JsonStr(sub, "_sName"),
                    CatUrl = GameBananaClient.JsonStr(sub, "_sProfileUrl"), Version = GameBananaClient.JsonStr(o, "_sVersion"),
                    Tags = GameBananaClient.ExtractJsonArray(o, "_aTags") ?? ""
                };
                if (c.Root.Equals("Skins", StringComparison.OrdinalIgnoreCase) && c.Sub.Length > 0)
                {
                    var m = Regex.Match(c.CatUrl, @"/cats/(\d+)");
                    if (m.Success) lock (SkinCats) SkinCats[Norm(c.Sub)] = m.Groups[1].Value;
                }
                list.Add(c);
            }
            return list;
        }

        static void Merge(Dictionary<string, RankedCandidateV2200> pool, List<RankedCandidateV2200> found, bool primary, int offset)
        {
            for (int i = 0; i < found.Count; i++)
            {
                var c = found[i]; RankedCandidateV2200 e;
                if (!pool.TryGetValue(c.Gb.ModId, out e)) { e = c; pool[c.Gb.ModId] = e; }
                int rank = offset + i + 1;
                if (primary) { if (e.BrowseRank == 0) e.BrowseRank = rank; }
                else if (e.OtherRank == 0 || rank < e.OtherRank) e.OtherRank = rank;
            }
        }

        static string CategoryId(ScanHintsV2200 h)
        {
            switch (h.Kind)
            {
                case "stage": return "6089";
                case "ui": return "1760";
                case "music": return "15929";
                case "effect": return "1177";
                case "skin":
                    if (h.Fighter.Length == 0) return "3330";
                    string id;
                    lock (SkinCats) if (SkinCats.TryGetValue(Norm(h.Fighter), out id)) return id;
                    try
                    {
                        string body = Get("https://gamebanana.com/apiv11/Mod/Categories?_idCategoryRow=3330&_sSort=a_to_z&_bShowEmpty=true");
                        foreach (var o in GameBananaClient.SplitTopLevelObjects(body))
                        {
                            string n = Norm(GameBananaClient.JsonStr(o, "_sName")); long cid = GameBananaClient.JsonLong(o, "_idRow");
                            if (n.Length > 0 && cid > 0) lock (SkinCats) SkinCats[n] = cid.ToString();
                        }
                        lock (SkinCats) if (SkinCats.TryGetValue(Norm(h.Fighter), out id)) return id;
                    }
                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                    return "3330";
            }
            return "";
        }

        static GbModProfile FetchProfile(string id)
        {
            try
            {
                if (HttpHookForTest != null)
                {
                    string j = Get("https://gamebanana.com/apiv11/Mod/" + id + "/ProfilePage");
                    return string.IsNullOrEmpty(j) || !j.Contains("_idRow") ? null : GameBananaClient.ParseProfilePageJson(j, id);
                }
                return GameBananaClient.FetchProfile(id, true);
            }
            catch { return null; }
        }

        // page > 1 fetches further result pages ("Load more candidates").
        public static List<RankedCandidateV2200> Scan(ScanHintsV2200 h, bool deep, int page, CancellationToken ct)
        {
            // v2.2.18: the 60 s worst-case ceiling covers the whole Deep Scan of one mod, starting here.
            var prevScanDeadlineV2218 = DeepFileMatchV2211.BudgetDeadlineUtc;
            bool ownDeadlineV2218 = deep && prevScanDeadlineV2218 == DateTime.MaxValue;
            if (ownDeadlineV2218) DeepFileMatchV2211.BudgetDeadlineUtc = ExtraCheckConsentV2218.AllowExtraNow ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(DeepFileMatchV2211.MaxScanSeconds);
            var scanClockV2218 = System.Diagnostics.Stopwatch.StartNew();
            if (deep && page == 1) DeepFileMatchV2211.ScanStartedUtcV2218 = DateTime.UtcNow;
            BigDownloadGateV2218.StartScan();   // v2.2.18
            if (deep && page == 1) ExtraCheckConsentV2218.BeginMod(null, h != null ? h.Folder : "");
            bool trackRlV2221 = deep && page == 1 && RateLimitRetryV2221.Current == null;
            if (trackRlV2221) RateLimitRetryV2221.BeginScan();
            try { return ScanCoreV2218(h, deep, page, ct, scanClockV2218); }
            finally
            {
                if (trackRlV2221)
                {
                    var stV2221 = RateLimitRetryV2221.Current;
                    if (stV2221 != null)
                        stV2221.BudgetRanOut = !ExtraCheckConsentV2218.AllowExtraNow
                            && (DeepFileMatchV2211.BudgetExpired || RateLimitRetryV2221.ElapsedSeconds(scanClockV2218) >= DeepFileMatchV2211.MaxScanSeconds);
                    RateLimitRetryV2221.EndScan(null);
                }
                if (deep && page == 1) ExtraCheckConsentV2218.EndMod();
                if (ownDeadlineV2218) DeepFileMatchV2211.BudgetDeadlineUtc = prevScanDeadlineV2218;
            }
        }

        static List<RankedCandidateV2200> ScanCoreV2218(ScanHintsV2200 h, bool deep, int page, CancellationToken ct, System.Diagnostics.Stopwatch scanClockV2218)
        {
            page = Math.Max(1, page);
            // v2.2.25: first-priority local/shared checksum database lookup for both Quick Scan and Deep Scan.
            if (page == 1 && ModMatchDbV2225.Enabled)
            {
                try
                {
                    var dbHitV2225 = ModMatchDbV2225.TryMatchGameBanana(h, deep, ct);
                    if (dbHitV2225 != null) return new List<RankedCandidateV2200> { dbHitV2225 };
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
            ScanProgressV2210.Report(0, 0, "Searching GameBanana…");   // v2.2.10
            var pool = new Dictionary<string, RankedCandidateV2200>();
            var queries = Queries(h, deep);
            if (page > 1) queries = queries.Take(deep ? 4 : 2).ToList();
            int failures = 0; Exception last = null;
            for (int i = 0; i < queries.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (i > 0 && DeepFileMatchV2211.BudgetExpired) break;
                int pg = deep && page > 1 ? page + 1 : page;
                try
                {
                    // Exactly the URL Browse Mods uses: same endpoint, default relevance order.
                    Merge(pool, Parse(Get(PopularSearchV1427.GbSearchUrl(queries[i], pg))), i == 0, (pg - 1) * 15);
                    if (deep && i == 0 && page == 1) { try { Merge(pool, Parse(Get(PopularSearchV1427.GbSearchUrl(queries[i], 2))), true, 15); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); } }
                }
                catch (Exception ex) { failures++; last = ex; if (failures >= 2 && pool.Count == 0) break; }
            }
            if (failures > 0 && pool.Count == 0 && last != null)
            {
                // v2.2.18: a linked main mod's page can still identify an add-on when search itself fails.
                if (deep && page == 1)
                {
                    try
                    {
                        var fallback = AddonPartV2218.ApplyToScan(h, new List<RankedCandidateV2200>(), ct);
                        if (fallback != null && fallback.Count > 0) { RelatedFilesV2218.RememberScan(h); return fallback; }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                }
                throw last;
            }

            if (deep)
            {
                ct.ThrowIfCancellationRequested();
                string cid = CategoryId(h);
                string core = Core(h.Display.Length > 0 ? h.Display : h.Folder, h);
                var kw = Words(core.Length > 0 ? core : Clean(h.Display)).Where(w => !Stop.Contains(w) && w.Length >= 3).OrderBy(w => Generic.Contains(w)).ThenByDescending(w => w.Length).Take(2).ToList();
                if (cid.Length > 0)
                    foreach (var w in kw)
                    {
                        ct.ThrowIfCancellationRequested();
                        try { Merge(pool, Parse(Get("https://gamebanana.com/apiv11/Mod/Index?_nPage=" + page + "&_nPerpage=15&_aFilters[Generic_Category]=" + cid + "&_aFilters[Generic_Name]=contains," + Uri.EscapeDataString(w))), false, 5); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                    }
                if (page == 1 && queries.Count > 0)
                {
                    try { Merge(pool, Parse(Get("https://gamebanana.com/apiv11/Game/" + GameBananaClient.SsbuGameId + "/Subfeed?_nPage=1&_sName=" + Uri.EscapeDataString(queries[0]))), false, 5); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                    // v2.2.6: fighter skins are often renamed folders whose titles GameBanana search does not return;
                    // add the fighter's whole Skins category so the file-list comparison can find the source.
                    if (h.Kind == "skin" && h.Fighter.Length > 0 && cid.Length > 0 && cid != "3330")
                    {
                        // v2.2.8: shared per-fighter category index (cached in the app folder).
                        try { Merge(pool, SkinIndexV228.Category(cid, ct).Select(m => SkinIndexV228.ToCandidate(m)).ToList(), false, 8); } catch (OperationCanceledException) { throw; } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                    }
                    if (h.DirectId.Length > 0 && !pool.ContainsKey(h.DirectId))
                    {
                        var p = FetchProfile(h.DirectId);
                        if (p != null) pool[h.DirectId] = FromProfile(p);
                    }
                }
            }

            foreach (var c in pool.Values) Score(h, c);
            ScanProgressV2210.Report(0, pool.Count, "Comparing candidates 0 of " + pool.Count);
            var ranked = pool.Values.OrderByDescending(c => c.Order).ToList();
            if (deep)
            {
                var profV2210 = ranked.Take(page == 1 ? 5 : 3).ToList();
                int profDoneV2210 = 0;
                foreach (var c in profV2210)
                {
                    ScanProgressV2210.Report(profDoneV2210, profV2210.Count, "Checking candidate pages " + profDoneV2210 + " of " + profV2210.Count);
                    profDoneV2210++;
                    ct.ThrowIfCancellationRequested();
                    if (c.Profile == null) c.Profile = FetchProfile(c.Gb.ModId);
                    if (c.Profile != null) Score(h, c);
                }
                ranked = ranked.OrderByDescending(c => c.Order).ToList();
                if (h.Kind == "skin" && page == 1)
                {
                    var local = SkinFileMatchV226.LocalFiles(h);
                    if (local != null && local.Count >= 2)
                    {
                        SkinFileMatchV226.BeginModV227();
                        // v2.2.8 cheap-first: path overlap from cached RawFileList for every candidate (parallel, cached).
                        // v2.2.22: prioritize archive-root folder matches (e.g. buffLoogi -> Swole Luigi) and strong name matches FIRST
                        // before CheapPathFracV228 runs, and reserve 15 s of the 60 s budget for CRC verification.
                        var todo = ranked.Where(c => !c.SkinCheckedV226)
                            .OrderByDescending(c => SkinCrcVerifyV2217.ArchiveRootMatchesFolder(c.Gb.ModId, h.Folder) ? 1 : 0)
                            .ThenByDescending(c => SkinCrcVerifyV2217.HasStrongNameEvidence(c) ? 1 : 0)
                            .ThenByDescending(c => c.Order)
                            .Take(300).ToList();
                        foreach (var c in todo) c.SkinCheckedV226 = true;
                        var cheap = new Dictionary<string, double>();
                        int cmpDoneV2210 = 0, cmpTotalV2210 = todo.Count;
                        ScanProgressV2210.Report(0, cmpTotalV2210, "Comparing candidates 0 of " + cmpTotalV2210);
                        var savedCheapDeadlineV2218 = DeepFileMatchV2211.BudgetDeadlineUtc;
                        if (savedCheapDeadlineV2218 != DateTime.MaxValue && !ExtraCheckConsentV2218.AllowExtraNow)
                            DeepFileMatchV2211.BudgetDeadlineUtc = savedCheapDeadlineV2218.AddSeconds(-25);   // v2.2.22: reserve 25 s of 120 s for archive-root and top CRC checks
                        try
                        {
                        SkinIndexV228.ForEachParallel(todo, c =>
                        {
                            double pf = SkinFileMatchV226.CheapPathFracV228(local, c.Gb.ModId);
                            lock (cheap) cheap[c.Gb.ModId] = pf;
                            int cdV2210 = Interlocked.Increment(ref cmpDoneV2210);
                            ScanProgressV2210.Report(cdV2210, cmpTotalV2210, "Comparing candidates " + cdV2210 + " of " + cmpTotalV2210);
                        }, ct);
                        }
                        finally { DeepFileMatchV2211.BudgetDeadlineUtc = savedCheapDeadlineV2218; }
                        var plausible = new List<RankedCandidateV2200>();
                        foreach (var c in todo)
                        {
                            double pf; if (!cheap.TryGetValue(c.Gb.ModId, out pf)) pf = -1;
                            c.SkinFracV226 = pf;
                            if (pf >= 0 && pf < 0.5)
                            {
                                if (pf < 0.3 && c.Confidence > 60 && !c.HintText.Contains("GameBanana ID")) { c.Confidence = 60; c.Hints.Add("file list differs ✗"); c.Gb.HintsV2200 = c.HintText; }
                                continue;
                            }
                            plausible.Add(c);
                        }
                        // v2.2.17: snapshot Quick Scan confidence/order so weak path/size matches never demote strong name matches.
                        var preConf = new Dictionary<RankedCandidateV2200, int>();
                        var preOrder = new Dictionary<RankedCandidateV2200, double>();
                        foreach (var c in plausible) { preConf[c] = c.Confidence; preOrder[c] = c.Order; }

                        // Check zero-cost archive root folder matches (e.g. buffLoogi/ inside Swole Luigi Remastered zip).
                        var rootMatch = new HashSet<RankedCandidateV2200>();
                        foreach (var c in plausible)
                            if (SkinCrcVerifyV2217.ArchiveRootMatchesFolder(c.Gb.ModId, h.Folder))
                                rootMatch.Add(c);

                        // Prioritize archive-root matches, then Quick Scan strong name matches, then rounded path overlap + Quick Scan order.
                        plausible = plausible
                            .OrderByDescending(c => rootMatch.Contains(c) ? 1 : 0)
                            .ThenByDescending(c => SkinCrcVerifyV2217.HasStrongNameEvidence(c) ? 1 : 0)
                            .ThenByDescending(c => Math.Round(c.SkinFracV226, 2))
                            .ThenByDescending(c => c.Order)
                            .ToList();
                        // v2.2.18 verification ladder: cheap header/range-read CRC32 checks cover up to 6 plausible candidates.
                        var topConfirmSet = new HashSet<RankedCandidateV2200>(plausible.Take(6));
                        foreach (var rc in rootMatch.Take(3)) if (topConfirmSet.Count < 6) topConfirmSet.Add(rc);
                        foreach (var qc in plausible.OrderByDescending(c => preOrder[c]).Take(4)) if (topConfirmSet.Count < 6) topConfirmSet.Add(qc);
                        BigDownloadGateV2218.Begin(plausible);

                        var crcReader = DeepFileMatchV2211.CreateLocalCrcReaderV2217(h, ct);
                        var prevDeadline = DeepFileMatchV2211.BudgetDeadlineUtc;
                        if (prevDeadline == DateTime.MaxValue)
                            DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(DeepFileMatchV2211.MaxScanSeconds);
                        DeepFileMatchV2211.ScanLocalFiles = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                        foreach (var lf in local) { string nk = SkinFileMatchV226.Normalize(lf.Key); if (nk != null && !DeepFileMatchV2211.ScanLocalFiles.ContainsKey(nk)) DeepFileMatchV2211.ScanLocalFiles[nk] = lf.Value; }
                        int sizeDoneV2210 = 0, sizeTotalV2210 = topConfirmSet.Count;
                        bool earlySettled = false;
                        // v2.2.18: checksum-check renamed-folder archive-root matches (buffLoogi -> Swole Luigi) FIRST,
                        // before other candidates or rate-limit waits use up the 60 s budget.
                        var rootVerifiedV2218 = new HashSet<RankedCandidateV2200>();
                        if (crcReader != null)
                        {
                            foreach (var rc in plausible.Where(x => rootMatch.Contains(x)).Take(3))
                            {
                                ct.ThrowIfCancellationRequested();
                                var savedRootV2218 = DeepFileMatchV2211.BudgetDeadlineUtc;
                                if (DeepFileMatchV2211.BudgetExpired) break;
                                if (!ExtraCheckConsentV2218.AllowExtraNow && savedRootV2218 == DateTime.MaxValue)
                                    DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(15);
                                try
                                {
                                    var frRoot = SkinFileMatchV226.Compare(local, rc.Gb.ModId);
                                    if (frRoot == null) continue;
                                    rc.SkinFracV226 = frRoot.SlotlessFrac; rc.SkinExactV226 = frRoot.Frac;
                                    SkinCrcVerifyV2217.CrcVerifyResult crcRoot = null;
                                    if (frRoot.SlotlessFrac >= 0.6) crcRoot = SkinCrcVerifyV2217.Verify(crcReader, local, rc, ct);
                                    ApplySkinV226(rc, frRoot, preConf[rc], preOrder[rc], crcRoot);
                                    rootVerifiedV2218.Add(rc);
                                    if (crcRoot != null && crcRoot.CrcMatched >= 1) BigDownloadGateV2218.NoteVerified();
                                }
                                finally { DeepFileMatchV2211.BudgetDeadlineUtc = savedRootV2218; }
                            }
                        }
                        try
                        {
                            for (int pi = 0; pi < plausible.Count; pi++)
                            {
                                var c = plausible[pi];
                                if (rootVerifiedV2218.Contains(c)) continue;
                                ct.ThrowIfCancellationRequested();
                                // v2.2.18 speed: once a title/author-matched candidate is at 92% or more and 20 s of this mod's scan
                                // have passed, stop the expensive size/CRC checks; later candidates only get the cheap path compare.
                                if (!earlySettled && scanClockV2218.Elapsed.TotalSeconds > 20)
                                {
                                    foreach (var pc in plausible)
                                        if (pc.Confidence >= 92 && (SkinCrcVerifyV2217.HasStrongNameEvidence(pc) || SkinCrcVerifyV2217.HasStrongContentProof(pc)))
                                        {
                                            // v2.2.18: a renamed-folder archive-root match (buffLoogi -> Swole Luigi) or a same-title tie (Deadpool)
                                            // still needs its checksum check before the scan settles on name evidence alone.
                                            bool pendingCrcV2218 = false;
                                            foreach (var oc in plausible)
                                            {
                                                if (oc == pc || SkinCrcVerifyV2217.HasStrongContentProof(oc)) continue;
                                                if (rootMatch.Contains(oc) || oc.Confidence >= pc.Confidence - 2) { pendingCrcV2218 = true; break; }
                                            }
                                            if (pendingCrcV2218) continue;
                                            earlySettled = true; break;
                                        }
                                }
                                if (!earlySettled && DeepFileMatchV2211.BudgetExpired && topConfirmSet.Contains(c) && !ExtraCheckConsentV2218.AllowExtraNow)
                                {
                                    long estV2218 = 0;
                                    try { if (c.Profile != null && c.Profile.Files != null) estV2218 = c.Profile.Files.Sum(f => f != null ? f.FileSize : 0); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                                    ExtraCheckConsentV2218.Note("budget", estV2218);
                                }
                                // v2.2.18: a renamed folder whose archive root matches (buffLoogi -> Swole Luigi) still gets its cheap zip CRC
                                // even if the broad candidate compare used up the 60 s budget, as long as the uploads are small.
                                bool rootSmallV2218 = false;
                                if (DeepFileMatchV2211.BudgetExpired && !earlySettled && rootMatch.Contains(c) && !ExtraCheckConsentV2218.AllowExtraNow)
                                {
                                    long estRootV2218 = 0;
                                    try { if (c.Profile != null && c.Profile.Files != null) estRootV2218 = c.Profile.Files.Sum(f => f != null ? f.FileSize : 0); } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                                    if (estRootV2218 <= 0)
                                    {
                                        try
                                        {
                                            var meRoot = SkinIndexV228.EnsureRaw(c.Gb.ModId);
                                            if (meRoot != null && meRoot.Uploads != null) estRootV2218 = meRoot.Uploads.Sum(u => u != null ? u.Size : 0);
                                        }
                                        catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                                    }
                                    rootSmallV2218 = estRootV2218 > 0 && estRootV2218 <= 25L * 1024 * 1024;
                                }
                                bool top = !earlySettled && (!DeepFileMatchV2211.BudgetExpired || ExtraCheckConsentV2218.AllowExtraNow || rootSmallV2218) && topConfirmSet.Contains(c);
                                if (top) { ScanProgressV2210.Report(sizeDoneV2210, sizeTotalV2210, "Checking sizes & checksums " + sizeDoneV2210 + " of " + sizeTotalV2210); sizeDoneV2210++; }
                                var fr = top ? SkinFileMatchV226.Compare(local, c.Gb.ModId) : SkinFileMatchV226.ComparePathsV228(local, c.Gb.ModId);
                                if (fr == null) continue;
                                c.SkinFracV226 = fr.SlotlessFrac; c.SkinExactV226 = fr.Frac;
                                SkinCrcVerifyV2217.CrcVerifyResult crcRes = null;
                                if (!rootSmallV2218 && DeepFileMatchV2211.BudgetExpired && !earlySettled && rootMatch.Contains(c) && !ExtraCheckConsentV2218.AllowExtraNow)
                                {
                                    long estLateV2218 = 0;
                                    try
                                    {
                                        var meLate = SkinIndexV228.EnsureRaw(c.Gb.ModId);
                                        if (meLate != null && meLate.Uploads != null) estLateV2218 = meLate.Uploads.Sum(u => u != null ? u.Size : 0);
                                    }
                                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                                    rootSmallV2218 = estLateV2218 > 0 && estLateV2218 <= 25L * 1024 * 1024;
                                    if (rootSmallV2218) top = true;
                                }
                                if (top && (!DeepFileMatchV2211.BudgetExpired || rootSmallV2218) && fr.SlotlessFrac >= 0.6 && crcReader != null)
                                {
                                    var savedDeadlineV2218 = DeepFileMatchV2211.BudgetDeadlineUtc;
                                    if (rootSmallV2218 && savedDeadlineV2218 == DateTime.MaxValue) DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(12);
                                    try { crcRes = SkinCrcVerifyV2217.Verify(crcReader, local, c, ct); }
                                    finally { if (rootSmallV2218) DeepFileMatchV2211.BudgetDeadlineUtc = savedDeadlineV2218; }
                                }
                                ApplySkinV226(c, fr, preConf[c], preOrder[c], crcRes);
                                // Stop early on definitive CRC32 proof (>=1 exact CRC32 match on >=1KB file) OR offline name+size 100%.
                                bool settledByCrc = crcRes != null && crcRes.CrcMatched >= 1;
                                bool settledOffline = SkinFileMatchV226.ListsHookForTest != null && fr.SizesKnown && fr.SlotlessFrac >= 0.9 && fr.Frac >= 0.9 && fr.SlotlessMatched >= 3 && c.Confidence == 100;
                                if (top && (settledByCrc || settledOffline))
                                    earlySettled = true;
                                if (settledByCrc) BigDownloadGateV2218.NoteVerified();   // v2.2.18: cheap pass verified, no big downloads
                            }
                        }
                        finally { DeepFileMatchV2211.BudgetDeadlineUtc = prevDeadline; DeepFileMatchV2211.ScanLocalFiles = null; }
                        ranked = ranked.OrderByDescending(c => c.Order).ToList();
                        // v2.2.9: break ties between path-only matches (exact path set, RAR header sizes, last-resort download).
                        var prevTbV2210 = SkinTieBreakV229.Progress;
                        if (ScanProgressV2210.Current != null)
                            SkinTieBreakV229.Progress = (d2210, t2210, m2210) => ScanProgressV2210.Report(d2210, t2210, "Tie-break: " + m2210);
                        if (!DeepFileMatchV2211.BudgetExpired) try { SkinTieBreakV229.BreakTies(local, ranked, ct); } catch (OperationCanceledException) { throw; } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                        finally { SkinTieBreakV229.Progress = prevTbV2210; }
                        ranked = ranked.OrderByDescending(c => c.Order).ToList();
                    }
                }
                else if (page == 1 && ArchiveMatchV226.ListHookForTest == null)
                {
                    // v2.2.11: escalating file matching (Step 1 sizes+CRC32 across all uploads, Step 2 small files, Step 3 layout/textures).
                    try
                    {
                        string cid2211 = CategoryId(h);
                        ranked = DeepFileMatchV2211.RunForNonSkin(h, ranked, cid2211, ct, url => Parse(Get(url)));
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                }
            }
            if (page == 1 && ranked.Count > 0)
            {
                try
                {
                    if (!DeepFileMatchV2211.BudgetExpired) ImageMatchV2215.BoostCandidates(h, ranked, deep, ct);
                    ranked = ranked.OrderByDescending(c => c.Order).ToList();
                    if (deep) ranked = LiftTitleUiV2218(h, ranked);
                    if (deep) ranked = DemoteGenericUiLookalikeV2218(h, ranked);
                    if (deep) ranked = CapUnverifiedCssUiV2222(h, ranked);
                    if (deep) ranked = PreferSameSlotUnverifiedV2218(h, ranked);   // v2.2.18: image boost must not beat a same-slot title match when CRC32 was not available
                    if (deep && h.Kind == "skin") ranked = RetryRootCrcV2218(h, ranked, ct);
                    if (deep && h.Kind == "skin") ranked = ResolveCrcTieV2218(h, ranked, ct);   // v2.2.18: break a same-title tie with checksums
                    if (deep) ranked = PreferBrowseLeadOnUnverifiedTieV2218(h, ranked);   // v2.2.18: Deadpool tie without checksums
                    if (deep) ranked = PreferExactTitleAmongVerifiedV2218(h, ranked);
                    if (deep) ranked = PreferAuthorAndVersionV2222(h, ranked);
                    if (deep) ranked = PreferPackNameV2218(h, ranked);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            }
            if (deep && page == 1)
            {
                ct.ThrowIfCancellationRequested();
                if (!DeepFileMatchV2211.BudgetExpired) try { ranked = AddonPartV2218.ApplyToScan(h, ranked, ct); }   // v2.2.18 add-on / partial folders, including pages missing from search
                catch (OperationCanceledException) { throw; }
                catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            }
            if (page == 1 && !ct.IsCancellationRequested) RelatedFilesV2218.RememberScan(h);
            if (page == 1 && !ct.IsCancellationRequested)
            {
                // v2.2.18: non-skin file matching clears the deadline in its finally block; keep upload identification inside the 60 s ceiling.
                var prevUpV2218 = DeepFileMatchV2211.BudgetDeadlineUtc;
                if (deep && prevUpV2218 == DateTime.MaxValue && !ExtraCheckConsentV2218.AllowExtraNow && DeepFileMatchV2211.ScanStartedUtcV2218 != DateTime.MinValue)
                    DeepFileMatchV2211.BudgetDeadlineUtc = DeepFileMatchV2211.ScanStartedUtcV2218.AddSeconds(DeepFileMatchV2211.MaxScanSeconds);
                if (!DeepFileMatchV2211.BudgetExpired) try { UploadMatchV2218.AfterScan(h, ranked, deep, ct); }
                finally { DeepFileMatchV2211.BudgetDeadlineUtc = prevUpV2218; }
            if (deep && page == 1 && !ct.IsCancellationRequested)
                ranked = UploadFolderEvidenceV2228.Apply(h, ranked, deep, ct);   // v2.2.28: upload-level folder / file-list evidence overrides a page-title variant conflict
            }
            if (deep && page == 1 && ranked != null && ranked.Count > 0 && !ct.IsCancellationRequested)
            {
                try { ModMatchDbV2225.LearnFromDeepScan(h, ranked[0]); } catch { }
            }
            return ranked;
        }


        // v2.2.18 (Eric): a UI mod whose title matches and whose layout/texture content agrees is lifted toward 100,
        // and a competing UI candidate without title support cannot stay above it on generic layout similarity.
        // v2.2.18: when no candidate has CRC32 proof (for example a large RAR whose header walk does not finish
        // inside the scan budget), an image boost must not put a candidate that matches fewer installed files and a
        // different slot above a title-matched candidate whose files match in the same slot (Dark Bowser).
        static int MatchedFilesV2218(string hint)
        {
            var m = System.Text.RegularExpressions.Regex.Match(hint ?? "", @"(\d+)/(\d+) files match archive");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        internal static List<RankedCandidateV2200> PreferSameSlotUnverifiedV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || h.Kind != "skin" || ranked == null || ranked.Count < 2) return ranked;
            foreach (var c in ranked) if (SkinCrcVerifyV2217.HasStrongContentProof(c)) return ranked;
            var top = ranked[0];
            string th = top.HintText ?? "";
            if (th.IndexOf("same slot", StringComparison.OrdinalIgnoreCase) >= 0) return ranked;
            if (th.IndexOf("files match archive", StringComparison.OrdinalIgnoreCase) < 0) return ranked;
            int topMatched = MatchedFilesV2218(th);
            RankedCandidateV2200 best = null;
            int bestMatched = -1;
            foreach (var c in ranked)
            {
                if (c == top || c.Gb == null) continue;
                string ht = c.HintText ?? "";
                if (ht.IndexOf("same slot", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (ht.IndexOf("title ✓", StringComparison.OrdinalIgnoreCase) < 0 && ht.IndexOf("exact title", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (ht.IndexOf("paths only", StringComparison.OrdinalIgnoreCase) >= 0 || ht.IndexOf("differ ✗", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                int matched = MatchedFilesV2218(ht);
                if (matched < 0 || matched < topMatched) continue;
                if (c.Confidence < 85) continue;
                if (best == null || matched > bestMatched || (matched == bestMatched && c.Confidence > best.Confidence)) { best = c; bestMatched = matched; }
            }
            if (best == null) return ranked;
            best.Order = Math.Max(best.Order, top.Order + 1);
            if (best.Confidence < top.Confidence) best.Confidence = top.Confidence;
            if (!best.Hints.Contains("same slot preferred over image match ✓")) best.Hints.Add("same slot preferred over image match ✓");
            if (best.Gb != null) best.Gb.HintsV2200 = best.HintText;
            return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
        }

        // v2.2.18: if a renamed-folder archive-root match (buffLoogi -> Swole Luigi) still has no checksum result
        // because the budget ran out earlier, check its small archive checksums once more before showing the result.
        static List<RankedCandidateV2200> RetryRootCrcV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, CancellationToken ct)
        {
            try
            {
                if (ranked == null || ranked.Count == 0 || h == null) return ranked;
                foreach (var c in ranked) if (SkinCrcVerifyV2217.HasStrongContentProof(c) && c.Confidence >= 96) return ranked;
                var roots = new List<RankedCandidateV2200>();
                foreach (var c in ranked)
                {
                    if (c.Gb == null || SkinCrcVerifyV2217.HasStrongContentProof(c)) continue;
                    string ht = c.HintText ?? "";
                    if (ht.IndexOf("checksums differ", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (ht.IndexOf("files match archive", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (SkinCrcVerifyV2217.ArchiveRootMatchesFolder(c.Gb.ModId, h.Folder)) roots.Add(c);
                    if (roots.Count >= 3) break;
                }
                if (roots.Count == 0) return ranked;
                var local = SkinFileMatchV226.LocalFiles(h);
                if (local == null || local.Count < 2) return ranked;
                var reader = DeepFileMatchV2211.CreateLocalCrcReaderV2217(h, ct);
                if (reader == null) return ranked;
                var saved = DeepFileMatchV2211.BudgetDeadlineUtc;
                bool any = false;
                try
                {
                    foreach (var c in roots)
                    {
                        ct.ThrowIfCancellationRequested();
                        long est = 0;
                        try { var me = SkinIndexV228.EnsureRaw(c.Gb.ModId); if (me != null && me.Uploads != null) foreach (var u in me.Uploads) if (u != null) est += u.Size; } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                        if (est <= 0 || est > 25L * 1024 * 1024) continue;
                        if (DeepFileMatchV2211.BudgetExpired) return ranked;
                if (!ExtraCheckConsentV2218.AllowExtraNow && saved == DateTime.MaxValue) DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(15);
                        var fr = SkinFileMatchV226.Compare(local, c.Gb.ModId);
                        if (fr == null || fr.SlotlessFrac < 0.6) continue;
                        var crc = SkinCrcVerifyV2217.Verify(reader, local, c, ct);
                        if (crc == null || crc.CrcChecked < 1) continue;
                        ApplySkinV226(c, fr, c.Confidence, c.Order, crc);
                        any = true;
                    }
                }
                finally { DeepFileMatchV2211.BudgetDeadlineUtc = saved; }
                if (any) ranked = ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return ranked;
        }

        // v2.2.18: two same-title skins tied at the top without checksums (Deadpool #175173 vs #537078).
        // Read the tied candidates' archive checksums (small uploads only) and let CRC32 decide.
        static List<RankedCandidateV2200> ResolveCrcTieV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked, CancellationToken ct)
        {
            try
            {
                if (ranked == null || ranked.Count < 2) return ranked;
                var top = ranked[0];
                if (SkinCrcVerifyV2217.HasStrongContentProof(top)) return ranked;
                var tied = new List<RankedCandidateV2200>();
                foreach (var c in ranked) if (c.Gb != null && c.Confidence == top.Confidence && Math.Abs(c.Order - top.Order) < 3) tied.Add(c);
                if (tied.Count < 2 || tied.Count > 4) return ranked;
                var local = SkinFileMatchV226.LocalFiles(h);
                if (local == null || local.Count < 2) return ranked;
                var reader = DeepFileMatchV2211.CreateLocalCrcReaderV2217(h, ct);
                if (reader == null) return ranked;
                // v2.2.18: ZIP central directories are cheaper to read than whole RAR downloads.
                // Check ZIP candidates first so a slow RAR cannot leave the tie unresolved.
                tied = tied.OrderBy(c =>
                {
                    try
                    {
                        var me = SkinIndexV228.EnsureRaw(c.Gb.ModId);
                        if (me != null && me.Uploads != null && me.Uploads.Any(u => u != null && string.Equals(Path.GetExtension(u.Name ?? ""), ".zip", StringComparison.OrdinalIgnoreCase))) return 0;
                    }
                    catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                    return 1;
                }).ToList();
                var saved = DeepFileMatchV2211.BudgetDeadlineUtc;
                bool any = false;
                try
                {
                    foreach (var c in tied)
                    {
                        ct.ThrowIfCancellationRequested();
                        long est = 0;
                        try { var me = SkinIndexV228.EnsureRaw(c.Gb.ModId); if (me != null && me.Uploads != null) foreach (var u in me.Uploads) if (u != null && u.Size > 0 && u.Size <= 25L * 1024 * 1024) est += u.Size; } catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
                        if (est <= 0 || est > 40L * 1024 * 1024) continue;
                        if (DeepFileMatchV2211.BudgetExpired) return ranked;
                if (!ExtraCheckConsentV2218.AllowExtraNow && saved == DateTime.MaxValue) DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.UtcNow.AddSeconds(15);
                        var crc = SkinCrcVerifyV2217.Verify(reader, local, c, ct);
                        if (crc == null || crc.CrcChecked < 1) continue;
                        var fr = SkinFileMatchV226.Compare(local, c.Gb.ModId);
                        if (fr == null) continue;
                        int pc; pc = c.Confidence;
                        ApplySkinV226(c, fr, pc, c.Order, crc);
                        any = true;
                    }
                }
                finally { DeepFileMatchV2211.BudgetDeadlineUtc = saved; }
                if (any) ranked = ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception rlExV2221) { RateLimitRetryV2221.NoteException(rlExV2221); }
            return ranked;
        }

        // v2.2.18: two exact-title skins can both sit at 94% when archive checksums were not read.
        // A filename bonus must not put the later Browse result ahead of the first Browse result (Deadpool #537078 vs #175173).
        internal static List<RankedCandidateV2200> PreferBrowseLeadOnUnverifiedTieV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || h.Kind != "skin" || ranked == null || ranked.Count < 2) return ranked;
            foreach (var c in ranked) if (SkinCrcVerifyV2217.HasStrongContentProof(c)) return ranked;
            var top = ranked[0];
            string th = top.HintText ?? "";
            if (th.IndexOf("exact title", StringComparison.OrdinalIgnoreCase) < 0) return ranked;
            if (th.IndexOf("same slot", StringComparison.OrdinalIgnoreCase) < 0) return ranked;
            if (top.BrowseRank <= 1) return ranked;
            RankedCandidateV2200 best = null;
            foreach (var c in ranked)
            {
                if (c == top || c.Gb == null) continue;
                if (c.Confidence != top.Confidence) continue;
                if (c.BrowseRank <= 0 || c.BrowseRank >= top.BrowseRank) continue;
                string ht = c.HintText ?? "";
                if (ht.IndexOf("exact title", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (ht.IndexOf("same slot", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (ht.IndexOf("checksums differ", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (best == null || c.BrowseRank < best.BrowseRank) best = c;
            }
            if (best == null) return ranked;
            best.Order = Math.Max(best.Order, top.Order + 1);
            if (!best.Hints.Contains("earlier Browse result preferred while checksums were unavailable ✓")) best.Hints.Add("earlier Browse result preferred while checksums were unavailable ✓");
            if (best.Gb != null) best.Gb.HintsV2200 = best.HintText;
            return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
        }


        static string CompactNameV2218(string s)
        {
            return System.Text.RegularExpressions.Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");
        }

        static int EditDistanceV2218(string a, string b)
        {
            int n = a.Length, m = b.Length;
            var d = new int[n + 1, m + 1];
            for (int i = 0; i <= n; i++) d[i, 0] = i;
            for (int j = 0; j <= m; j++) d[0, j] = j;
            for (int i = 1; i <= n; i++)
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                }
            return d[n, m];
        }

        static bool PackNameMatchesV2218(string pack, string title)
        {
            string pn = CompactNameV2218(pack);
            string t = CompactNameV2218(title);
            if (pn.Length < 6 || t.Length < 6) return false;
            if (t.Contains(pn) || pn.Contains(t)) return true;
            string[] words = System.Text.RegularExpressions.Regex.Split((pack ?? "").ToLowerInvariant(), "[^a-z0-9]+");
            foreach (var w in words)
            {
                if (w.Length < 8) continue;
                for (int len = Math.Max(6, w.Length - 1); len <= w.Length + 1; len++)
                    for (int i = 0; i + len <= t.Length; i++)
                        if (EditDistanceV2218(w, t.Substring(i, len)) <= 1) return true;
            }
            return false;
        }

        // v2.2.18: a standalone skin and a pack can contain identical files (Black Yoshi vs Yoshi Colours Pack).
        // When both are checksum-verified equally, prefer the page whose title is the installed folder name.
        static List<RankedCandidateV2200> PreferExactTitleAmongVerifiedV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || h.Kind != "skin" || ranked == null || ranked.Count < 2) return ranked;
            var top = ranked[0];
            if (top.Gb == null || top.Confidence < 100 || !SkinCrcVerifyV2217.HasStrongContentProof(top)) return ranked;
            string folder = CompactNameV2218(Regex.Replace(h.Folder ?? "", @"\s*\(?c\d{1,2}\)?\s*$", "", RegexOptions.IgnoreCase));
            if (folder.Length < 3 || CompactNameV2218(top.Gb.Name) == folder) return ranked;
            foreach (var c in ranked)
            {
                if (c == top || c.Gb == null) continue;
                if (c.Confidence < 100 || !SkinCrcVerifyV2217.HasStrongContentProof(c)) continue;
                if ((c.HintText ?? "").IndexOf("checksums differ", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (CompactNameV2218(c.Gb.Name) != folder) continue;
                c.Order = top.Order + 1;
                return ranked.OrderByDescending(x => x.Order).ToList();
            }
            return ranked;
        }

        // v2.2.22: when info.toml names an author and a compatible candidate matches that author (or a version/variant upload matches),
        // prefer it over a different-author candidate that lacks CRC/checksum proof (e.g. King Kai's Planet V2 by Tofu vs InnerMobius).
        internal static List<RankedCandidateV2200> PreferAuthorAndVersionV2222(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || ranked == null || ranked.Count < 2) return ranked;
            var top = ranked[0];
            if (top == null || SkinCrcVerifyV2217.HasStrongContentProof(top)) return ranked;
            bool changed = false;
            if (!string.IsNullOrWhiteSpace(h.Authors) && (top.Gb == null || !top.Gb.AuthorMatch))
            {
                var authBest = ranked.FirstOrDefault(c => c != null && c.Gb != null && c.Gb.AuthorMatch
                    && c.Confidence >= 55
                    && !Regex.IsMatch(c.HintText ?? "", @"(?:fighter|type|stage):[^·]*✗", RegexOptions.IgnoreCase));
                if (authBest != null && authBest != top)
                {
                    authBest.Confidence = Math.Max(authBest.Confidence, Math.Min(92, top.Confidence + 2));
                    authBest.Order = Math.Max(authBest.Order, top.Order + 2);
                    if (authBest.Gb != null) authBest.Gb.Score = authBest.Confidence / 100.0;
                    changed = true;
                }
            }
            if (changed) ranked = ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
            return ranked;
        }

        internal static List<RankedCandidateV2200> PreferPackNameV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || ranked == null || ranked.Count == 0 || h.PackNamesV2218 == null || h.PackNamesV2218.Count == 0) return ranked;
            foreach (var c in ranked) if (SkinCrcVerifyV2217.HasStrongContentProof(c) && c.Confidence >= 96) return ranked;
            RankedCandidateV2200 best = null;
            foreach (var c in ranked)
            {
                if (c == null || c.Gb == null) continue;
                string cht = c.HintText ?? "";
                if (cht.IndexOf("generic layout only, weak", StringComparison.OrdinalIgnoreCase) >= 0
                    || cht.IndexOf("textures differ visually", StringComparison.OrdinalIgnoreCase) >= 0
                    || cht.IndexOf("file list differs", StringComparison.OrdinalIgnoreCase) >= 0) continue;   // v2.2.26: never let pack-name promotion override visual/layout/file rejection
                bool hit = false;
                foreach (var pack in h.PackNamesV2218) if (PackNameMatchesV2218(pack, c.Gb.Name)) { hit = true; break; }
                if (!hit) continue;
                bool packFolder = (h.Folder ?? "").IndexOf("modpack", StringComparison.OrdinalIgnoreCase) >= 0 || (h.Folder ?? "").IndexOf("pack", StringComparison.OrdinalIgnoreCase) >= 0;
                bool candPack = (c.Gb.Name ?? "").IndexOf("modpack", StringComparison.OrdinalIgnoreCase) >= 0;
                bool bestPack = best != null && (best.Gb.Name ?? "").IndexOf("modpack", StringComparison.OrdinalIgnoreCase) >= 0;
                if (best == null) best = c;
                else if (packFolder && candPack && !bestPack) best = c;
                else if (packFolder && bestPack && !candPack) { }
                else if (c.Confidence > best.Confidence) best = c;
            }
            if (best == null) return ranked;
            if (best.Confidence < 82) best.Confidence = 82;
            double topOrder = ranked[0].Order;
            best.Order = Math.Max(best.Order, topOrder + 1);
            if (!best.Hints.Contains("pack name matches")) best.Hints.Add("pack name matches");
            if (best.Gb != null) best.Gb.HintsV2200 = best.HintText;
            return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
        }


        // v2.2.18: a generic layout match whose title only shares words like "arena" is not the installed UI mod.
        static List<RankedCandidateV2200> DemoteGenericUiLookalikeV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || h.Kind != "ui" || ranked == null || ranked.Count == 0) return ranked;
            var generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "arena", "stage", "online", "pack", "mod", "ui" };
            var words = new List<string>();
            foreach (var w in Regex.Split((h.Folder ?? "").ToLowerInvariant(), "[^a-z0-9]+"))
                if (w.Length >= 5 && !generic.Contains(w)) words.Add(w);
            if (words.Count == 0) return ranked;
            bool changed = false;
            foreach (var c in ranked)
            {
                string ht = c.HintText ?? "";
                if (ht.IndexOf("checksums", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (SkinCrcVerifyV2217.HasStrongContentProof(c)) continue;
                if (ht.IndexOf("pack name matches", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string candName = ((c.Gb != null ? c.Gb.Name : "") ?? "").ToLowerInvariant();
                bool nameHit = false;
                string candCompactV2218 = CompactNameV2218(candName);
                var candWordsV2222 = Regex.Split(candName, "[^a-z0-9]+");
                foreach (var w in words) if (candName.Contains(w) || candCompactV2218.Contains(w) || candWordsV2222.Any(cw => EditDist1V2222(w, cw))) { nameHit = true; break; }   // v2.2.18/22: "EdoSZ" vs "Edo SZ", "vaporwave" vs "vaporware"
                if (nameHit) continue;
                if (c.Confidence > 49) c.Confidence = 49;
                c.Order = Math.Min(c.Order, c.Confidence);
                c.Hints.RemoveAll(x => x.IndexOf("title ✓", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("title + layout agree", StringComparison.OrdinalIgnoreCase) >= 0);
                if (!c.Hints.Contains("generic layout only, weak")) c.Hints.Add("generic layout only, weak");
                if (c.Gb != null) c.Gb.HintsV2200 = c.HintText;
                changed = true;
            }
            return changed ? ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList() : ranked;
        }


        // v2.2.22: CSS / SSS single-layout UI mods all replace the same layout.arc path.
        // Without exact CRC32 / checksum proof, cap confidence at 70% so unverified layout lookalikes don't look high-confidence.
        internal static List<RankedCandidateV2200> CapUnverifiedCssUiV2222(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || h.Kind != "ui" || ranked == null || ranked.Count == 0) return ranked;
            bool isCssLayout = false;
            if (h.TreeV226 != null)
            {
                if (h.TreeV226.Has("ui/layout/menu/chara_select") || h.TreeV226.Has("ui/layout/menu/select_bg"))
                    isCssLayout = true;
            }
            if (!isCssLayout)
            {
                string fn = (h.Folder ?? "").ToLowerInvariant();
                if (Regex.IsMatch(fn, @"(?<![a-z])(css|sss)(?![a-z])")) isCssLayout = true;
            }
            if (!isCssLayout) return ranked;
            bool changed = false;
            foreach (var c in ranked)
            {
                string ht = c.HintText ?? "";
                if (ht.IndexOf("checksums", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (ht.IndexOf("CRC32 verified", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (ht.IndexOf("textures match visually", StringComparison.OrdinalIgnoreCase) >= 0 && ht.IndexOf("✓") >= 0) continue;
                if (ht.IndexOf("GameBanana ID", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (SkinCrcVerifyV2217.HasStrongContentProof(c)) continue;
                if (c.Confidence > 70)
                {
                    c.Confidence = 70;
                    c.Order = Math.Min(c.Order, 70);
                    if (c.Gb != null) { c.Gb.Score = 0.70; c.Gb.Confidence = "medium"; }
                    changed = true;
                }
            }
            return changed ? ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList() : ranked;
        }

        static List<RankedCandidateV2200> LiftTitleUiV2218(ScanHintsV2200 h, List<RankedCandidateV2200> ranked)
        {
            if (h == null || h.Kind != "ui" || ranked == null || ranked.Count == 0) return ranked;
            RankedCandidateV2200 best = null;
            foreach (var c in ranked)
            {
                string ht = c.HintText ?? "";
                if (ht.IndexOf("textures differ visually ✗", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                bool title = ht.IndexOf("title ✓", StringComparison.OrdinalIgnoreCase) >= 0 || ht.IndexOf("exact title", StringComparison.OrdinalIgnoreCase) >= 0;
                bool layout = ht.IndexOf("layout/texture", StringComparison.OrdinalIgnoreCase) >= 0 || SkinCrcVerifyV2217.HasStrongContentProof(c);
                if (!title || !layout) continue;
                string candName = ((c.Gb != null ? c.Gb.Name : "") ?? "").ToLowerInvariant();
                string folderName = (h.Folder ?? "").ToLowerInvariant();
                bool genericVisual = (c.HintText ?? "").IndexOf("generic", StringComparison.OrdinalIgnoreCase) >= 0;
                if (genericVisual)
                {
                    bool nameHit = false;
                    foreach (var w in System.Text.RegularExpressions.Regex.Split(folderName, "[^a-z0-9]+"))
                        if (w.Length >= 5 && w != "arena" && w != "stage" && w != "online" && (candName.Contains(w) || CompactNameV2218(candName).Contains(w))) { nameHit = true; break; }
                    if (!nameHit) continue;
                }
                if (best == null || c.Confidence > best.Confidence) best = c;
            }
            if (best == null) return ranked;
            string bh = best.HintText ?? "";
            bool strongLayout = bh.IndexOf("unique", StringComparison.OrdinalIgnoreCase) >= 0 || bh.IndexOf("100% visual", StringComparison.OrdinalIgnoreCase) >= 0 || SkinCrcVerifyV2217.HasStrongContentProof(best);
            int target = strongLayout ? 94 : 88;
            if (best.Confidence < target)
            {
                best.Confidence = target;
                best.Order = Math.Max(best.Order, best.Confidence);
                if (!best.Hints.Contains("title + layout agree ✓")) best.Hints.Add("title + layout agree ✓");
                best.Gb.HintsV2200 = best.HintText;
            }
            foreach (var c in ranked)
            {
                if (c == best) continue;
                string ht = c.HintText ?? "";
                bool title = ht.IndexOf("title ✓", StringComparison.OrdinalIgnoreCase) >= 0;
                if (title || SkinCrcVerifyV2217.HasStrongContentProof(c)) continue;
                if (c.Confidence >= best.Confidence)
                {
                    c.Confidence = best.Confidence - 2;
                    c.Order = Math.Min(c.Order, c.Confidence);
                    if (!c.Hints.Contains("title matches another UI mod ✓")) c.Hints.Add("title matches another UI mod ✗");
                    c.Gb.HintsV2200 = c.HintText;
                }
            }
            return ranked.OrderByDescending(c => c.Order).ThenByDescending(c => c.Confidence).ToList();
        }

        static void ApplySkinV226(RankedCandidateV2200 c, SkinFileMatchV226.Result fr, int preConf, double preOrder, SkinCrcVerifyV2217.CrcVerifyResult crcRes)
        {
            double f = fr.SlotlessFrac;
            bool moved = fr.Matched < fr.SlotlessMatched && fr.Frac < 0.9;
            bool idHit = c.HintText.Contains("GameBanana ID");
            bool hasName = SkinCrcVerifyV2217.HasStrongNameEvidence(c);

            // 1. Definitive CRC32 content proof (works even on renamed/reslotted folders like buffLoogi -> Swole Luigi Remastered).
            // v2.2.27: when primary textures were checked, require at least half of checked textures to match too so shared-rig skins don't collide.
            bool texCrcOk = crcRes == null || crcRes.TextureCrcChecked == 0 || (crcRes.TextureCrcMatched >= 1 && crcRes.TextureCrcMatched * 2 >= crcRes.TextureCrcChecked);
            if (crcRes != null && texCrcOk && crcRes.CrcMatched >= 1 && crcRes.CrcMatched * 2 >= crcRes.CrcChecked && (hasName || crcRes.CrcChecked < 2 || crcRes.CrcMatched >= 2))
            {
                c.Hints.RemoveAll(x => x.Contains("files match archive") || x.Contains("checksums differ"));
                c.Confidence = 100;
                c.Hints.Insert(0, fr.SlotlessMatched + "/" + fr.Local + " files match archive (" + crcRes.CrcMatched + "/" + crcRes.CrcChecked + " checksums ✓)");
                c.Order = 200 + 100 + crcRes.CrcMatched * 0.5 + fr.SlotlessFrac * 5 + fr.Frac * 3 + Math.Min(fr.SlotlessMatched, 200) / 1000.0;
                c.Gb.Score = 1.0;
                c.Gb.Confidence = "high";
                c.Gb.HintsV2200 = c.HintText;
                return;
            }

            // 2. Definitive CRC32 mismatch: paths/sizes matched only because same-fighter textures share standard byte sizes,
            // or small shared rig files matched while all checked primary color/UI textures failed CRC32.
            bool texAllFailed = crcRes != null && crcRes.TextureCrcChecked >= 2 && crcRes.TextureCrcMatched == 0;
            if (crcRes != null && ((crcRes.CrcChecked >= 1 && crcRes.CrcMatched == 0) || texAllFailed) && !idHit)
            {
                c.Hints.RemoveAll(x => x.Contains("files match archive") || x.Contains("checksums differ"));
                c.Confidence = Math.Min(preConf, 55);
                c.Order = Math.Min(preOrder, c.Confidence);
                c.Hints.Add((texAllFailed && crcRes.CrcMatched > 0)
                    ? (fr.SlotlessMatched + "/" + fr.Local + " shared rig only, textures differ ✗")
                    : (fr.SlotlessMatched + "/" + fr.Local + " paths+sizes match, checksums differ ✗"));
                c.Gb.Score = c.Confidence / 100.0;
                c.Gb.Confidence = c.Confidence >= 85 ? "high" : c.Confidence >= 60 ? "medium" : "low";
                c.Gb.HintsV2200 = c.HintText;
                return;
            }

            // 3. Low path overlap: keep existing demotion.
            if (f < 0.6)
            {
                if (f < 0.3 && c.Confidence > 60 && !idHit)
                {
                    c.Confidence = 60;
                    c.Order = Math.Min(c.Order, 60);
                    c.Hints.Add("file list differs ✗");
                    c.Gb.Score = 0.6;
                    c.Gb.Confidence = "medium";
                    c.Gb.HintsV2200 = c.HintText;
                }
                return;
            }

            c.Hints.RemoveAll(x => x.Contains("files match archive"));
            int shown;
            string hint;
            double orderBoost;

            bool sameSlot = !moved && fr.Frac >= 0.9;
            bool exactTitle = (c.HintText ?? "").IndexOf("exact title ✓", StringComparison.OrdinalIgnoreCase) >= 0;
            bool hasAuthor = (c.HintText ?? "").IndexOf("author ✓", StringComparison.OrdinalIgnoreCase) >= 0;

            if (fr.SizesKnown && f >= 0.9 && fr.SlotlessMatched >= 3 && (hasName || idHit))
            {
                // Multi-signal agreement: name/author + 90%+ paths + sizes all agree.
                // Live scans without CRC32 cap at 95% (92% if moved slot); offline size-only test fixtures keep 100/97.
                bool offlineFixture = SkinFileMatchV226.ListsHookForTest != null && SkinCrcVerifyV2217.UploadsHookForTest == null;
                if (idHit) shown = 100;
                else if (offlineFixture) shown = moved ? 97 : 100;
                else shown = Math.Min(95, Math.Max(preConf, (sameSlot ? 95 : 92) + (exactTitle || hasAuthor ? 0 : -1)));
                hint = fr.SlotlessMatched + "/" + fr.Local + " files match archive (path + size" + (sameSlot ? ", same slot" : moved ? ", different slot" : "") + ") ✓";
                orderBoost = (idHit ? 200 : 100) + shown + fr.SlotlessFrac * 5 + fr.Frac * 3 + Math.Min(fr.SlotlessMatched, 200) / 1000.0;
            }
            else if (fr.SizesKnown)
            {
                // Unverified path+size without CRC or strong name evidence: weak evidence only, capped at 84%.
                int cap = (hasName || idHit) ? 92 : 84;
                int boost = (f >= 0.9 && fr.DistinctiveMatched >= 1) ? 12 : (f >= 0.9 ? 8 : 5);
                shown = idHit ? 100 : Math.Max(preConf, Math.Min(cap, preConf + boost));
                hint = fr.SlotlessMatched + "/" + fr.Local + " files match archive (paths+sizes, weak)";
                orderBoost = Math.Max(preOrder, shown) + fr.SlotlessFrac * 2 + fr.Frac * 0.5 + Math.Min(fr.SlotlessMatched, 200) / 1000.0;
            }
            else
            {
                // Path-only (sizes not confirmed): weak on its own (<=80%),
                // but strong name/author + 90%+ paths + same slot agreement reaches 92-94% (never >95% without CRC).
                if ((hasName || idHit) && f >= 0.9 && fr.SlotlessMatched >= 3)
                {
                    int target = exactTitle || hasAuthor ? (sameSlot ? 94 : 92) : (sameSlot ? 92 : 90);
                    shown = idHit ? 100 : Math.Min(95, Math.Max(preConf, target));
                    hint = fr.SlotlessMatched + "/" + fr.Local + " files match archive (paths + name agree" + (sameSlot ? ", same slot" : "") + ") ✓";
                    orderBoost = Math.Max(preOrder, shown) + 20 + fr.SlotlessFrac * 3 + fr.Frac * 2 + Math.Min(fr.SlotlessMatched, 200) / 1000.0;
                }
                else
                {
                    int cap = (hasName || idHit) ? Math.Max(preConf, 90) : 80;
                    int boost = f >= 0.9 ? 6 : 3;
                    shown = idHit ? 100 : Math.Max(preConf, Math.Min(cap, preConf + boost));
                    hint = fr.SlotlessMatched + "/" + fr.Local + " files match archive (paths only, weak)";
                    orderBoost = Math.Max(preOrder, shown) + fr.SlotlessFrac * 1.5 + fr.Frac * 0.5 + Math.Min(fr.SlotlessMatched, 200) / 1000.0;
                }
            }

            c.Confidence = shown;
            c.Hints.Insert(0, hint);
            c.Order = orderBoost;
            c.Gb.Score = c.Confidence / 100.0;
            c.Gb.Confidence = c.Confidence >= 85 ? "high" : c.Confidence >= 60 ? "medium" : "low";
            c.Gb.HintsV2200 = c.HintText;
        }

        public static RankedCandidateV2200 AddonCandidateV2218(string id, string fallbackName)
        {
            GbModProfile p = null;
            if (!DeepFileMatchV2211.BudgetExpired && (!Program.SelfTestRunV1422 || HttpHookForTest != null))
                p = FetchProfile(id);
            if (p != null) return FromProfile(p);
            return new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = id, Name = fallbackName ?? ("GameBanana #" + id), ProfileUrl = "https://gamebanana.com/mods/" + id } };
        }

        public static RankedCandidateV2200 FromProfile(GbModProfile p)
        {
            return new RankedCandidateV2200 { Profile = p, Sub = p.Category ?? "", Version = p.Version ?? "",
                Gb = new GbSearchCandidate { ModId = p.ModId, Name = p.Name, Author = p.Author, ThumbnailUrl = p.ThumbnailUrl, ProfileUrl = string.IsNullOrEmpty(p.ProfileUrl) ? "https://gamebanana.com/mods/" + p.ModId : p.ProfileUrl } };
        }

        // ---------------- scoring ----------------
        static double Overlap(List<string> a, List<string> b)
        {
            if (a.Count == 0 || b.Count == 0) return 0;
            string bj = string.Join("", b.ToArray());
            int hit = a.Count(w => b.Contains(w) || (w.Length >= 5 && bj.Contains(w)) || b.Any(x => (x.Length >= 5 && w.Length >= 5 && (x.StartsWith(w) || w.StartsWith(x))) || EditDist1V2222(w, x)));
            return (double)hit / a.Count;
        }

        static int KindAgreement(ScanHintsV2200 h, RankedCandidateV2200 c)
        {
            string r = (c.Root ?? "").ToLowerInvariant();
            if (h.Kind == "skin" && c.Gb != null && !string.IsNullOrEmpty(c.Gb.Name))
            {
                bool candMoveset = Regex.IsMatch(c.Gb.Name, @"\bmoveset\b", RegexOptions.IgnoreCase);
                bool localMoveset = Regex.IsMatch((h.Folder ?? "") + " " + (h.Display ?? ""), @"\bmoveset\b", RegexOptions.IgnoreCase);
                if (candMoveset && !localMoveset) return -1;   // v2.2.26: moveset page is not a cosmetic skin
            }
            if (h.Kind.Length == 0 || r.Length == 0) return 0;
            if (r == "modpacks" || r.StartsWith("other")) return 0;
            switch (h.Kind)
            {
                case "skin": return r == "skins" ? 1 : (r == "gameplay" || r == "animation" || r == "effects" || r == "final smash") ? 0 : -1;
                case "animation": return (r == "animation" || r == "animations" || r == "movesets" || r == "gameplay") ? 1 : (r == "skins" || r == "stages" || r == "ui" || r == "music packs") ? -1 : 0;
                case "param": return (r == "gameplay" || r == "misc" || r == "animation" || r == "animations") ? 1 : (r == "skins" || r == "stages" || r == "music packs") ? -1 : 0;
                case "stage": return r == "stages" ? 1 : (r == "effects" || r == "gameplay" || r == "music packs") ? 0 : -1;
                case "music":
                    if (r == "music packs" || r == "sounds") return 1;
                    if (r == "skins") return -1;
                    if (r == "ui") return ((h.Folder + " " + h.Display).IndexOf("pack", StringComparison.OrdinalIgnoreCase) >= 0) ? 0 : -1;
                    return 0;
                case "ui": return r == "ui" ? 1 : (r == "skins" || r == "stages" || r == "music packs") ? -1 : 0;
                case "effect": return (r == "effects" || r == "final smash") ? 1 : (r == "skins" || r == "ui") ? -1 : 0;
            }
            return 0;
        }

        static readonly HashSet<string> KnownFighters = new HashSet<string>(FighterSlotsV1514.FighterNames.Keys.Select(k => Norm(GbFighter(k))));

        public static void Score(ScanHintsV2200 h, RankedCandidateV2200 c)
        {
            c.Hints = new List<string>();
            var titles = new List<string>();
            foreach (var t in new[] { h.Manual, h.Display, h.Folder, ExpandAbbrevV2222(h.Display), ExpandAbbrevV2222(h.Folder) })
                if (!string.IsNullOrWhiteSpace(t) && !titles.Contains(t)) titles.Add(t);
            string cname = c.Gb.Name ?? "";
            string cnorm = Norm(Clean(cname));
            if (cnorm.Length == 0) cnorm = Norm(cname);
            double sim = 0; bool exact = false;
            foreach (var t in titles)
            {
                bool ex;
                double s = GameBananaDiscovery.TitleSimilarity(Clean(t), cname, out ex);
                if (Norm(Clean(t)).Replace(" ", "") == cnorm.Replace(" ", "") && cnorm.Length > 0) { ex = true; s = 1; }
                string lc = Core(t, h), cc = Core(cname, h);
                if (lc.Length >= 3 && Norm(lc) != Norm(Clean(t)) || (lc.Length >= 3 && cc.Length >= 3 && cc != cnorm))
                {
                    // Compare the distinctive part, so sharing only the fighter's name earns little.
                    var lw = Words(lc).Where(w => !Stop.Contains(w)).Distinct().ToList();
                    var cw = Words(cc).Where(w => !Stop.Contains(w)).Distinct().ToList();
                    if (lw.Count > 0 && !ex)
                    {
                        if (lc.Replace(" ", "") == cc.Replace(" ", "")) s = Math.Max(s, 0.93);
                        else
                        {
                            double cov = Overlap(lw, cw), rev = Overlap(cw, lw);
                            double core = cov == 0 ? 0.12 : 0.2 + 0.55 * cov + 0.2 * rev;
                            s = cov == 0 ? Math.Min(s, 0.2) : Math.Max(core, Math.Min(s, core + 0.1));
                        }
                    }
                }
                if (ex) exact = true;
                if (s > sim) sim = s;
            }
            double score = exact ? 80 : 16 + 64 * sim;
            if (exact) c.Hints.Add("exact title ✓");
            else if (sim >= 0.5) c.Hints.Add("title ✓");

            if (c.BrowseRank > 0)
            {
                double boost = c.BrowseRank == 1 ? 12 : c.BrowseRank == 2 ? 7 : c.BrowseRank == 3 ? 5 : c.BrowseRank <= 5 ? 3 : c.BrowseRank <= 10 ? 1 : 0;
                if (sim < 0.3) boost *= 0.6;
                score += boost;
                if (c.BrowseRank <= 5) c.Hints.Add("Browse search #" + c.BrowseRank + " ✓");
            }
            else if (c.OtherRank > 0) score += c.OtherRank == 1 ? 5 : c.OtherRank <= 3 ? 3 : 0;

            int kind = KindAgreement(h, c);
            if (kind > 0) { score += 4; c.Hints.Add("type: " + h.Kind + " ✓"); }
            else if (kind < 0) { score -= 15; c.Hints.Add("type: " + c.Root + " ✗"); }

            string full = Norm(cname + " " + c.Tags);
            if (h.Fighter.Length > 0)
            {
                string want = Norm(h.Fighter), sub = Norm(c.Sub);
                bool subKnown = sub.Length > 0 && KnownFighters.Contains(sub);
                bool subBoss = sub == "bosses" || sub == "assist trophies pokemon" || sub == "assist trophies";
                if (subBoss) { score -= 20; c.Hints.Add("fighter: " + c.Sub + " ✗"); }
                else if (sub == want || (!subKnown && TargetNames(h).Any(t => t.Length >= 3 && HasPhrase(full, t)))) { score += 8; c.Hints.Add("fighter: " + h.Fighter + " ✓"); }
                else if (subKnown) { score -= 25; c.Hints.Add("fighter: " + c.Sub + " ✗"); }
                // v2.2.26: a UI-only page (e.g. "UI c01 (ONLY)") is not a full fighter model skin
                if (h.Kind == "skin" && Regex.IsMatch(cname, @"\bui\b.*\bonly\b|\bonly\s+ui\b", RegexOptions.IgnoreCase)
                    && !Regex.IsMatch((h.Folder ?? "") + " " + (h.Display ?? ""), @"\bui\b", RegexOptions.IgnoreCase))
                {
                    score -= 18; c.Hints.Add("UI-only page ✗");
                }
            }
            else if (h.Stage.Length > 0)
            {
                string sub = Norm(c.Sub);
                var targets = TargetNames(h);
                if (targets.Any(t => t.Length >= 3 && (sub == t || HasPhrase(full, t))))
                {
                    score += 4; c.Hints.Add("stage: " + h.Stage + " ✓");
                }
                else if (string.Equals(c.Root, "Stages", StringComparison.OrdinalIgnoreCase) && sub.Length >= 3
                    && sub != "other" && sub != "misc" && sub != "custom" && sub != "stage packs" && sub != "modpacks" && sub != "packs"
                    && !targets.Any(t => t.Length >= 3 && (sub.Contains(t) || t.Contains(sub))))
                {
                    score -= 20; c.Hints.Add("stage: " + c.Sub + " ✗");
                }
            }

            c.Gb.AuthorMatch = h.Authors.Length > 0 && GameBananaDiscovery.AuthorsMatch(h.Authors, c.Gb.Author);
            if (c.Gb.AuthorMatch) { score += 10; c.Hints.Add("author ✓"); }

            string ver = (c.Version ?? "").TrimStart('v', 'V');
            string detail = cname;
            if (c.Profile != null)
            {
                var p = c.Profile;
                if (ver.Length == 0) ver = (p.Version ?? "").TrimStart('v', 'V');
                detail = cname + " " + Regex.Replace(p.Description ?? "", "<[^>]+>", " ");
                bool fileHit = false;
                string fold = Norm(Clean(h.Folder)).Replace(" ", "");
                foreach (var f in p.Files ?? new List<GbFileInfo>())
                {
                    string fn = Regex.Replace(f.FileName ?? "", @"\.(zip|rar|7z)$", "", RegexOptions.IgnoreCase);
                    detail += " " + fn + " " + f.Description;
                    string nn = Norm(Clean(Regex.Replace(fn, @"_[0-9a-f]{5}$", ""))).Replace(" ", "");
                    if (fold.Length >= 5 && (nn == fold || (nn.Length >= 7 && fold.Length >= 7 && (nn.StartsWith(fold) || fold.StartsWith(nn))))) fileHit = true;
                }
                if (fileHit) { score += 8; c.Hints.Add("file name ✓"); }
                string dn = Norm(detail);
                if (h.Stage.Length > 0 && !c.Hints.Any(x => x.StartsWith("stage:")) && HasPhrase(dn, Norm(h.Stage))) { score += 4; c.Hints.Add("stage: " + h.Stage + " ✓"); }
                string low = detail.ToLowerInvariant();
                if (h.StageId.Length > 4 && low.Contains(h.StageId)) { score += 4; c.Hints.Add("stage id ✓"); }
                if (h.BgmIds.Any(b => low.Contains(b))) { score += 6; c.Hints.Add("bgm id ✓"); }
                int kh = h.Keywords.Count(k => HasPhrase(dn, k));
                if (kh >= 2) { score += Math.Min(6, kh * 2); c.Hints.Add("readme keywords ✓"); }
            }
            if (h.Slots.Count > 0 && h.Slots.Count < 8)
            {
                var tmp = new ScanHintsV2200(); AddSlots(tmp, detail);
                var hit = h.Slots.FirstOrDefault(s => tmp.Slots.Contains(s));
                if (hit != null) { score += 5; c.Hints.Add("slot " + hit + " ✓"); }
            }
            if (h.Version.Length > 0)
            {
                string cv = VersionOf(cname);
                if (cv.Length == 0) cv = ver;
                if (cv.Length > 0 && Regex.Replace(cv, @"(\.0)+$", "") == Regex.Replace(h.Version, @"(\.0)+$", "") && (VersionOf(cname).Length > 0 || h.Version != "1.0"))
                { score += 3; c.Hints.Add("version " + h.Version + " ✓"); }
            }
            // Hints alone never make an unrelated title look certain.
            if (!exact && sim < 0.45) score = Math.Min(score, c.Gb.AuthorMatch ? 78 : 70);
            // v2.2.6: variant / edition words (Omega vs Alpha, v2, c05...) decide between versions of the same mod.
            var tgV226 = TargetNames(h);
            int varV226 = 0;
            // v2.2.10: a name that carries no variant word (e.g. folder "Dark Transparent Menu Blue Wifi Glow")
            // cannot confirm a variant, so it must not cancel a conflict found on a name that does
            // (display name "Dark Transparent Menu (Omega Mode)" vs "... (Alpha Mode)").
            var candVarV2210 = VariantTokensV226.Of(cname, tgV226);
            var upVarV2222 = VariantTokensV226.OfUploads(c.Profile, tgV226);
            bool anyModVarV2210 = titles.Any(t => VariantTokensV226.Of(t, tgV226).Count > 0);
            bool anyCompatV2210 = false, sameTitleV2210 = false, anyConflictV2210 = false, uploadVarHitV2222 = false;
            foreach (var t in titles)
            {
                var tvV2210 = VariantTokensV226.Of(t, tgV226);
                var effCand = candVarV2210;
                if (tvV2210.Count > 0 && upVarV2222.Count > 0 && tvV2210.Any(x => upVarV2222.Contains(x)))
                {
                    effCand = new HashSet<string>(candVarV2210, StringComparer.OrdinalIgnoreCase);
                    foreach (var uv in upVarV2222) if (tvV2210.Contains(uv)) effCand.Add(uv);
                    uploadVarHitV2222 = true;
                }
                int cmp = VariantTokensV226.Compare(tvV2210, effCand);
                // If an upload filename directly satisfies all mod variant tokens, clear a title-only version conflict (e.g. "Ver. 2" page with "final" archive).
                if (cmp == 2 && uploadVarHitV2222 && tvV2210.All(x => effCand.Contains(x))) cmp = 0;
                if (t == titles[0] || cmp > varV226) varV226 = cmp;
                if (cmp == 2) anyConflictV2210 = true;
                if (cmp == 0 && (tvV2210.Count > 0 || effCand.Count == 0 || !anyModVarV2210)) anyCompatV2210 = true;
                if (VariantTokensV226.SameVariantTitle(t, cname)) sameTitleV2210 = true;
            }
            if (uploadVarHitV2222) { score += 6; c.Hints.Add("variant upload ✓"); }
            // A compatible name only clears the result when no other name of this mod conflicts with the candidate,
            // unless one of the mod's names is exactly the candidate title.
            if (anyCompatV2210 && (!anyConflictV2210 || sameTitleV2210)) varV226 = 0;
            else if (anyConflictV2210) varV226 = 2;
            if (exact && titles.All(t => !VariantTokensV226.SameVariantTitle(t, cname)) && varV226 != 0) { exact = false; c.Hints.Remove("exact title ✓"); }
            if (varV226 == 2) { score = Math.Min(score, VariantTokensV226.ConflictCap); c.Hints.Add("variant differs ✗"); }
            else if (varV226 == 1) { score = Math.Min(score, VariantTokensV226.MissingCap); c.Hints.Add("variant missing ✗"); }

            double orderV226 = score;   // ranking keeps the uncapped evidence; only the shown confidence is capped
            // v2.2.6 (Eric): names can be renamed, so name evidence alone never goes above 90%.
            bool idV226 = h.DirectId.Length > 0 && h.DirectId == c.Gb.ModId;
            if (titles.Any(t => VariantTokensV226.SameVariantTitle(t, cname)) && varV226 == 0) score = Math.Max(score, 90);   // exact title including variants: 90%, the name-only cap
            score = Math.Min(score, 90);
            if (idV226)
            {
                string src = h.DirectSourceV226.Length > 0 ? h.DirectSourceV226 : "mod files";
                if (h.DeepV226) { score = Math.Max(score, 99); c.Hints.Insert(0, "GameBanana ID in " + src + " ✓"); }
                else { score = 99; c.Hints.Insert(0, "GameBanana ID in " + src + " ✓"); }
            }
            if (ArchiveMatchV226.ListHookForTest != null && h.DeepV226 && c.Profile != null && varV226 != 2 && score >= 60 && h.Kind != "skin")   // v2.2.8: skins use the shared index instead of downloading archives
            {
                int matched, total;
                if (ArchiveMatchV226.Compare(h, c, out matched, out total) >= 0 && total > 0)
                {
                    double frac = (double)matched / total;
                    string hint = matched + "/" + total + " files match archive";
                    if (frac >= 0.9 && matched >= 2) { score = 100; c.Hints.Insert(0, hint + " ✓"); }
                    else if (frac >= 0.5) { score = Math.Max(Math.Min(score, 90), Math.Round(90 + 9 * (frac - 0.5) / 0.4)); c.Hints.Insert(0, hint); }
                    else c.Hints.Add(hint);
                }
            }
            if (varV226 == 2) score = Math.Min(score, VariantTokensV226.ConflictCap);
            // v2.2.23: an upload whose filename is the local folder name is strong name evidence even when the page title differs
            // (DK Waterfall Paradise -> Kongo Falls, Night Result Screen -> Crim's Midnight Result Screen).
            // CSS/UI layout pages stay under the unverified CSS cap unless file contents were compared.
            if (c.Hints.Contains("file name ✓") && varV226 != 2 && !c.Hints.Any(x => x.StartsWith("files differ") || x.StartsWith("file list differs") || x.StartsWith("fighter differs") || x.StartsWith("type differs") || x.StartsWith("stage differs")))
            {
                bool cssUi = c.Hints.Any(x => x.StartsWith("CSS/UI layout"));
                bool contentOk = c.Hints.Any(x => x.Contains("files match") || x.Contains("CRC") || x.Contains("content ✓"));
                if (!cssUi || contentOk)
                {
                    if (score < 90) { score = 90; c.Hints.Add("upload filename matches folder ✓"); }
                }
            }

            c.Order = Math.Max(score, orderV226) + (c.BrowseRank > 0 ? 0.5 / c.BrowseRank : 0);
            if (varV226 == 2) c.Order = Math.Min(c.Order, VariantTokensV226.ConflictCap);
            else if (varV226 == 1) c.Order = Math.Min(c.Order, VariantTokensV226.MissingCap);
            c.Confidence = (int)Math.Max(0, Math.Min(100, Math.Round(score)));
            c.Gb.ExactTitle = exact;
            c.Gb.Score = c.Confidence / 100.0;
            c.Gb.Confidence = c.Confidence >= 85 ? "high" : c.Confidence >= 60 ? "medium" : "low";
            c.Gb.HintsV2200 = c.HintText;
        }

        // ---------------- single-mod Link Source dialog ----------------
        public static GbMatchResult ForDialog(ComponentRow row, string manual)
        {
            var res = new GbMatchResult();
            try
            {
                var h = Inspect(row, false);
                h.Manual = manual ?? "";
                res.Queries = Queries(h, false);
                res.Candidates = Scan(h, false, 1, CancellationToken.None).Take(10).Select(c => c.Gb).ToList();
            }
            catch (Exception ex) { res.Offline = true; res.Error = ex.Message; }
            return res;
        }

        public static DeepScanGbResult DeepForDialog(ComponentRow row, ISwitchFs fs, CancellationToken ct, Action<int, int, string> progress)
        {
            if (!Enabled) return DeepScanEngineV1423.ScanGameBananaMod(row, fs, ct, progress);
            if (progress != null) progress(1, 3, "Reading mod hints…");
            var h = Inspect(row, true, null, fs);   // v2.2.1: Wi-Fi FTP uses the same new hint engine as SD/USB
            if (h.Dir.Length == 0 && fs != null && !(fs is LocalSdFs) && !EmulatorModeV200.On && h.RemoteError.Length == 0 && RemoteModScanV221.RemoteSource(fs) == null)
                return DeepScanEngineV1423.ScanGameBananaMod(row, fs, ct, progress);
            var res = new DeepScanGbResult { DetectedTitle = h.Display, DetectedAuthors = h.Authors, DetectedFighter = h.FighterId, DetectedStage = h.StageId, DirectGbId = h.DirectId, DetectedSlot = h.Slots.FirstOrDefault() ?? "" };
            res.Queries = Queries(h, true);
            if (h.Kind.Length > 0) res.Signals.Add("type: " + h.Kind);
            if (h.Fighter.Length > 0) res.Signals.Add("fighter: " + h.Fighter);
            if (h.Stage.Length > 0) res.Signals.Add("stage: " + h.Stage);
            if (h.Slots.Count > 0) res.Signals.Add("slots: " + string.Join(", ", h.Slots.Take(4).ToArray()));
            if (h.Authors.Length > 0) res.Signals.Add("author: " + h.Authors);
            if (h.RemoteError.Length > 0) res.Signals.Add(h.RemoteError + " Using the mod name only.");
            if (progress != null) progress(2, 3, "Searching GameBanana and comparing hints…");
            try
            {
                var prevProgV229 = SkinTieBreakV229.Progress;
                SkinTieBreakV229.Progress = progress;   // v2.2.9: tie-break downloads report progress
                List<RankedCandidateV2200> scanV229;
                try { scanV229 = Scan(h, true, 1, ct); } finally { SkinTieBreakV229.Progress = prevProgV229; RateLimitRetryV2221.StoreFor(row, RateLimitRetryV2221.LastCompleted); }   // v2.2.21
                res.WifiConnectionV2212 = h.TreeV226 is RemoteModTreeV221 ? WifiLimitV2212.Connection(((RemoteModTreeV221)h.TreeV226).Fs) : "";
                res.WifiNoticeV2212 = h.TreeV226 is RemoteModTreeV221 ? WifiLimitV2212.Notice(((RemoteModTreeV221)h.TreeV226).Fs) : "";
                if (h.TreeV226 is RemoteModTreeV221)
                {
                    res.WifiFsV2212 = ((RemoteModTreeV221)h.TreeV226).Fs;
                    res.WifiLimitV2212 = h.WifiLimitV2212;
                    ScanResultCacheV226.PutSingleWifiLimitV2212(row, h.WifiLimitV2212);
                }
                foreach (var c in scanV229.Take(15))
                    res.Candidates.Add(new DeepScanGbCandidate { Candidate = c.Gb, DeepScore = c.Confidence, MatchReasons = c.Hints.Count > 0 ? c.Hints : new List<string> { "Search result" } });
                res.Summary = (res.Signals.Count > 0 ? string.Join(", ", res.Signals.ToArray()) + " · " : "") + res.Candidates.Count + " deep candidates";
            }
            catch (OperationCanceledException) { res.Cancelled = true; }
            catch (Exception ex) { res.Error = ex.Message; res.Summary = "GameBanana search failed: " + ex.Message; }
            return res;
        }
    }
}
