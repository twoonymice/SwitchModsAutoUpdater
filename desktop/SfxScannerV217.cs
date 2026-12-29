// v2.1.7 (Eric): Sound Effects tab of Sounds Mod Manager.
// Scans sound/bank/fighter, sound/bank/fighter_voice, sound/se, sound/bank/stage, sound/bank/common, sound/bank/narration
// and se_<fighter> / vc_<fighter> files; detects the fighter + costume slot and whether the SFX is bundled with a fighter
// model mod (fighter/<codename>/model/...). Enabled state and conflicts follow the active ARCropolis workspace.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class SfxEntryV217
    {
        public string ModName = "", ModPath = "", Category = "", Fighter = "", Slot = "", Key = "", SampleFile = "";
        public int FileCount;
        internal SfxEntryV217 CopyV2123() { return (SfxEntryV217)MemberwiseClone(); }
        public bool Enabled = true, InConflict, Winner, BundledModel;

        public string FighterDisplay
        {
            get
            {
                if (Fighter.Length == 0) return Category;
                return SfxScannerV217.FighterName(Fighter) + (Slot.Length > 0 ? " " + Slot : "");
            }
        }

        public string Subtitle
        {
            get
            {
                string s = FighterDisplay;
                if (Fighter.Length > 0 && Category.Length > 0) s += "  -  " + Category;
                s += BundledModel ? "  -  bundled with " + SfxScannerV217.FighterName(Fighter) + " model mod" : "  -  sound-only mod";
                // v2.1.17: conflicts are shown by the color-matched Conflicts (N) button, not inline text.
                return s;
            }
        }
    }

    public static partial class SfxScannerV217
    {
        static readonly string[][] Dirs = {
            new[] { "sound/bank/fighter", "Fighter SFX" },
            new[] { "sound/bank/fighter_voice", "Fighter Voice" },
            new[] { "sound/se", "Sound Effects" },
            new[] { "sound/bank/stage", "Stage SFX" },
            new[] { "sound/bank/common", "Common SFX" },
            new[] { "sound/bank/narration", "Narration" },
        };

        static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"mario","Mario"},{"donkey","Donkey Kong"},{"link","Link"},{"samus","Samus"},{"samusd","Dark Samus"},{"yoshi","Yoshi"},{"kirby","Kirby"},{"fox","Fox"},{"pikachu","Pikachu"},{"luigi","Luigi"},{"ness","Ness"},{"captain","Captain Falcon"},{"purin","Jigglypuff"},{"peach","Peach"},{"daisy","Daisy"},{"koopa","Bowser"},{"popo","Ice Climbers"},{"sheik","Sheik"},{"zelda","Zelda"},{"mariod","Dr. Mario"},{"pichu","Pichu"},{"falco","Falco"},{"marth","Marth"},{"lucina","Lucina"},{"younglink","Young Link"},{"ganon","Ganondorf"},{"mewtwo","Mewtwo"},{"roy","Roy"},{"chrom","Chrom"},{"gamewatch","Mr. Game & Watch"},{"metaknight","Meta Knight"},{"pit","Pit"},{"pitb","Dark Pit"},{"szerosuit","Zero Suit Samus"},{"wario","Wario"},{"snake","Snake"},{"ike","Ike"},{"ptrainer","Pokemon Trainer"},{"diddy","Diddy Kong"},{"lucas","Lucas"},{"sonic","Sonic"},{"dedede","King Dedede"},{"pikmin","Olimar"},{"lucario","Lucario"},{"robot","R.O.B."},{"toonlink","Toon Link"},{"wolf","Wolf"},{"murabito","Villager"},{"rockman","Mega Man"},{"wiifit","Wii Fit Trainer"},{"rosetta","Rosalina & Luma"},{"littlemac","Little Mac"},{"gekkouga","Greninja"},{"palutena","Palutena"},{"pacman","Pac-Man"},{"reflet","Robin"},{"shulk","Shulk"},{"koopajr","Bowser Jr."},{"duckhunt","Duck Hunt"},{"ryu","Ryu"},{"ken","Ken"},{"cloud","Cloud"},{"kamui","Corrin"},{"bayonetta","Bayonetta"},{"inkling","Inkling"},{"ridley","Ridley"},{"simon","Simon"},{"richter","Richter"},{"krool","King K. Rool"},{"shizue","Isabelle"},{"gaogaen","Incineroar"},{"packun","Piranha Plant"},{"jack","Joker"},{"brave","Hero"},{"buddy","Banjo & Kazooie"},{"dolly","Terry"},{"master","Byleth"},{"tantan","Min Min"},{"pickel","Steve"},{"edge","Sephiroth"},{"eflame","Pyra"},{"elight","Mythra"},{"demon","Kazuya"},{"trail","Sora"},{"miifighter","Mii Brawler"},{"miiswordsman","Mii Swordfighter"},{"miigunner","Mii Gunner"}
        };

        public static string FighterName(string code)
        {
            string n;
            if (!string.IsNullOrEmpty(code) && Names.TryGetValue(code, out n)) return n;
            if (string.IsNullOrEmpty(code)) return "";
            return char.ToUpperInvariant(code[0]) + code.Substring(1);
        }

        static bool IsSound(string f)
        {
            string e = (Path.GetExtension(f) ?? "").ToLowerInvariant();
            return e == ".nus3audio" || e == ".nus3bank" || e == ".lopus" || e == ".wav" || e == ".patch3audio";
        }

        public static void DetectFighter(string modDir, string rel, string fileName, out string fighter, out string slot)
        {
            fighter = ""; slot = "";
            string low = (rel ?? "").Replace('\\', '/').ToLowerInvariant();
            var m = Regex.Match(low, @"(?:^|/)fighter(?:_voice)?/([a-z0-9]+)/");
            if (m.Success && Names.ContainsKey(m.Groups[1].Value)) fighter = m.Groups[1].Value;
            string fn = (fileName ?? "").ToLowerInvariant();
            if (fighter.Length == 0 && (fn.StartsWith("se_", StringComparison.Ordinal) || fn.StartsWith("vc_", StringComparison.Ordinal)))
            {
                foreach (var kv in Names.Keys.OrderByDescending(k => k.Length))
                {
                    string rest = fn.Substring(3);
                    if (rest == kv || rest.StartsWith(kv + "_", StringComparison.Ordinal) || rest.StartsWith(kv + ".", StringComparison.Ordinal)
                        || (rest.StartsWith(kv, StringComparison.Ordinal) && rest.Length > kv.Length && char.IsDigit(rest[kv.Length])))
                    { fighter = kv; break; }
                }
            }
            var sm = Regex.Match(low + "/" + fn, @"(?:^|[/_])(c0[0-7])(?:[/_.]|$)");
            if (sm.Success) slot = sm.Groups[1].Value;
            if (slot.Length == 0 && fighter.Length > 0)
            {
                try
                {
                    string fd = Path.Combine(modDir, "fighter", fighter);
                    if (Directory.Exists(fd))
                    {
                        var slots = Directory.GetDirectories(fd, "*", SearchOption.AllDirectories).Select(Path.GetFileName)
                            .Where(x => Regex.IsMatch(x ?? "", @"^c0[0-7]$")).Distinct().OrderBy(x => x).ToList();
                        if (slots.Count == 1) slot = slots[0];
                    }
                }
                catch { }
            }
        }

        public static bool HasModel(string modDir, string fighter)
        {
            try
            {
                if (string.IsNullOrEmpty(fighter)) return false;
                string fd = Path.Combine(modDir, "fighter", fighter);
                if (!Directory.Exists(fd)) return false;
                return Directory.GetDirectories(fd, "model", SearchOption.AllDirectories).Length > 0;
            }
            catch { return false; }
        }

        internal static List<SfxEntryV217> ScanOneV2123(string mod)
        {
            var list = new List<SfxEntryV217>();
            string modName = Path.GetFileName(mod);
            if (modName.StartsWith(".", StringComparison.Ordinal)) return list;
            var ws = new WorkspaceStateV217();
                    foreach (var d in Dirs)
                    {
                        string dir = Path.Combine(mod, d[0].Replace('/', '\\'));
                        if (!Directory.Exists(dir)) continue;
                        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(IsSound).OrderBy(x => SoundFileActionsV2121.IsDisabled(x) ? 1 : 0).ThenBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                        if (files.Count == 0) continue;
                        var groups = new Dictionary<string, SfxEntryV217>(StringComparer.OrdinalIgnoreCase);
                        foreach (string f in files)
                        {
                            string rel = f.Substring(mod.Length).TrimStart('\\', '/');
                            string fighter, slot;
                            DetectFighter(mod, rel, SoundFileActionsV2121.BaseName(f), out fighter, out slot);
                            string key = d[0] + "|" + fighter;
                            SfxEntryV217 e;
                            if (!groups.TryGetValue(key, out e))
                            {
                                e = new SfxEntryV217 { ModName = modName, ModPath = mod, Category = d[1], Fighter = fighter, Slot = slot, Key = key, SampleFile = f, Enabled = ws.IsEnabled(mod) };
                                e.BundledModel = HasModel(mod, fighter);
                                groups[key] = e;
                            }
                            else if (e.Slot.Length == 0 && slot.Length > 0) e.Slot = slot;
                            if (!SoundAudioDiscoveryV2118.IsPlayableAudioFile(e.SampleFile) && SoundAudioDiscoveryV2118.IsPlayableAudioFile(f)) e.SampleFile = f;
                        e.FileCount++;
                        }
                        list.AddRange(groups.Values);
                    }
            return list;
        }

        public static List<SfxEntryV217> Scan(string root, string choiceKey = null)
        {
            var list = new List<SfxEntryV217>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            var ws = WorkspaceStateV217.Read(root, choiceKey);
            foreach (string sub in new[] { "mods", "disabled_mods" })
            {
                string baseDir = Path.Combine(root, "ultimate", sub);
                if (!Directory.Exists(baseDir)) continue;
                foreach (string mod in Directory.GetDirectories(baseDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    string modName = Path.GetFileName(mod);
                    if (modName.StartsWith(".", StringComparison.Ordinal)) continue;
                    var scopeV2123 = SoundsScanCacheV2123.Scope;
                    if (scopeV2123 != null)
                    {
                        foreach (var ce in scopeV2123.Mod(mod).Sfx) { var cp = ce.CopyV2123(); cp.Enabled = ws.IsEnabled(mod); list.Add(cp); }
                        continue;
                    }
                    foreach (var d in Dirs)
                    {
                        string dir = Path.Combine(mod, d[0].Replace('/', '\\'));
                        if (!Directory.Exists(dir)) continue;
                        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(IsSound).OrderBy(x => SoundFileActionsV2121.IsDisabled(x) ? 1 : 0).ThenBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                        if (files.Count == 0) continue;
                        var groups = new Dictionary<string, SfxEntryV217>(StringComparer.OrdinalIgnoreCase);
                        foreach (string f in files)
                        {
                            string rel = f.Substring(mod.Length).TrimStart('\\', '/');
                            string fighter, slot;
                            DetectFighter(mod, rel, SoundFileActionsV2121.BaseName(f), out fighter, out slot);
                            string key = d[0] + "|" + fighter;
                            SfxEntryV217 e;
                            if (!groups.TryGetValue(key, out e))
                            {
                                e = new SfxEntryV217 { ModName = modName, ModPath = mod, Category = d[1], Fighter = fighter, Slot = slot, Key = key, SampleFile = f, Enabled = ws.IsEnabled(mod) };
                                e.BundledModel = HasModel(mod, fighter);
                                groups[key] = e;
                            }
                            else if (e.Slot.Length == 0 && slot.Length > 0) e.Slot = slot;
                            if (!SoundAudioDiscoveryV2118.IsPlayableAudioFile(e.SampleFile) && SoundAudioDiscoveryV2118.IsPlayableAudioFile(f)) e.SampleFile = f;
                        e.FileCount++;
                        }
                        list.AddRange(groups.Values);
                    }
                }
            }
            foreach (var g in list.Where(x => x.Enabled && !SoundFileActionsV2121.IsDisabled(x.SampleFile)).GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                var ordered = g.OrderBy(x => x.ModName, StringComparer.OrdinalIgnoreCase).ToList();
                if (ordered.Select(x => x.ModName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
                    foreach (var x in ordered) x.InConflict = true;
                ordered[ordered.Count - 1].Winner = true;
            }
            return list.OrderBy(x => x.Enabled ? 0 : 1).ThenBy(x => x.Fighter, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ModName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---------- thumbnails ----------
        public static Func<string, BitmapSource> VanillaRenderHookForTest;

        public static string FindCharaRender(string modDir, string fighter, string slot)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return "";
                var cands = new List<string>();
                foreach (string ui in new[] { "ui/replace/chara", "ui/replace_patch/chara" })
                {
                    string d = Path.Combine(modDir, ui.Replace('/', '\\'));
                    if (Directory.Exists(d)) cands.AddRange(Directory.GetFiles(d, "*.bntx", SearchOption.AllDirectories));
                }
                string[] tiers = { "chara_1", "chara_3", "chara_4", "chara_0" };
                Func<string, int> tier = p =>
                {
                    string n = Path.GetFileName(p).ToLowerInvariant();
                    for (int i = 0; i < tiers.Length; i++) if (n.StartsWith(tiers[i] + "_", StringComparison.Ordinal)) return i;
                    return 9;
                };
                string fl = (fighter ?? "").ToLowerInvariant();
                var ranked = cands.Where(p => tier(p) < 9)
                    .Where(p => fl.Length == 0 || Path.GetFileName(p).ToLowerInvariant().Contains("_" + fl + "_"))
                    .OrderBy(p => !string.IsNullOrEmpty(slot) && Path.GetFileNameWithoutExtension(p).ToLowerInvariant().EndsWith("_" + slot, StringComparison.Ordinal) ? 0 : 1)
                    .ThenBy(tier).ToList();
                return ranked.Count > 0 ? ranked[0] : "";
            }
            catch { return ""; }
        }

        public static BitmapSource VanillaRender(string fighter)
        {
            try
            {
                if (string.IsNullOrEmpty(fighter)) fighter = "mario";
                if (VanillaRenderHookForTest != null) return VanillaRenderHookForTest(fighter);
                string norm = StockIconsV167.NormalizeCodename(fighter);
                string cachePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "fighter_renders", norm + ".png");
                if (File.Exists(cachePath)) return StockIconsV167.LoadPng(cachePath);
                if (Program.SelfTestRunV1422) return null;
                foreach (string url in new[] { SmashModDetailsLoaderV170.RenderArtBaseUrl + norm + "_00.png", StockIconsV167.UrlFor(norm) })
                {
                    byte[] b = AvatarThumbFallbackV186.GetBytes(url);
                    var bmp = b != null && b.Length > 0 ? GbThumbnails.Decode(b) : null;
                    if (bmp != null)
                    {
                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                            using (var fs = File.Create(cachePath)) enc.Save(fs);
                        }
                        catch { }
                        return bmp;
                    }
                }
            }
            catch { }
            return null;
        }

        public static Border MakeThumb(SfxEntryV217 e, double w, double h)
        {
            var g = new Grid();
            var box = new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = g,
                Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x24, 0x36)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x4A, 0x66)), BorderThickness = new Thickness(1),
                Tag = "SfxThumbV217:styled", Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center
            };
            string local = FindCharaRender(e.ModPath, e.Fighter, e.Slot);
            if (local.Length > 0)
            {
                try
                {
                    string png = ExpandedThumbDiscoveryV17136.DecodeAnyTextureToCachedPng(local, 256);
                    var bmp = string.IsNullOrEmpty(png) ? null : ModThumbnailsV161.LoadNoLock(png);
                    if (bmp != null) { ThumbFallbackV217.PutImage(box, bmp, ":image"); box.Tag = "SfxThumbV217:chara"; return box; }
                }
                catch { }
            }
            try
            {
                string mp = ModThumbnailsV161.ResolveMusicThumbV171(e.ModPath, e.ModName);
                if (!string.IsNullOrEmpty(mp))
                {
                    var bmp = ModThumbnailsV161.LoadNoLock(mp);
                    if (bmp != null) { ThumbFallbackV217.PutImage(box, bmp, ":image"); box.Tag = "SfxThumbV217:preview"; return box; }
                }
                string cp, ck;
                if (ModThumbnailsV161.TryGetCachedThumbV17129(e.ModPath, e.ModName, "", out cp, out ck) && !string.IsNullOrEmpty(cp))
                {
                    var bmp = ModThumbnailsV161.LoadNoLock(cp);
                    if (bmp != null) { ThumbFallbackV217.PutImage(box, bmp, ":image"); box.Tag = "SfxThumbV217:cache"; return box; }
                }
            }
            catch { }
            var card = ThumbFallbackV217.StyledCard(e.Fighter.Length > 0 ? FighterName(e.Fighter) : e.Category, e.ModName, "\u266B");
            var inner = card.Child; card.Child = null;
            g.Children.Add(inner);
            var job = e;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource bmp = null; string kind = "";
                try
                {
                    var t = ThumbFallbackV217.ResolveModPreview(job.ModPath, job.ModName, "");
                    if (t != null && t.Image != null) { bmp = t.Image; kind = "source"; }
                    if (bmp == null) { bmp = VanillaRender(job.Fighter); kind = "vanilla"; }
                }
                catch { bmp = null; }
                if (bmp == null) return;
                var b2 = bmp; string k2 = kind;
                try { ThumbSwapBatcherV189.Post(box.Dispatcher, delegate { ThumbFallbackV217.PutImage(box, b2, ":image"); box.Tag = "SfxThumbV217:" + k2; }); } catch { }
            });
            return box;
        }
    }
}
