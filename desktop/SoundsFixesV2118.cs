// v2.1.18 (Eric): Sounds Mod Manager fixes.
// - Shared main-list button style helper (colors, border, hover, size, radius) reused by Sounds Mod Manager buttons.
// - Per-track stage thumbnails for multi-stage packs (never one arbitrary stage for every track).
// - Sounds Manager thumbnails routed through the main-list resolver chain (user link -> own preview -> in-mod picker ->
//   source discovery / GameBanana -> vanilla stage / neutral Results card).
// - Audio discovery for the media player (incl. renamed stream folders and root .wav) with clear status messages.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    // v2.1.18: ONE definition of the main mod list button look, shared by the main list (gallery + mod menu) and the
    // Sounds Mod Manager so the two can't drift. Colors match the main-list row colors (ApplyRowButtonColorsV1784).
    public static class MainListButtonStyleV2118
    {
        static readonly Dictionary<string, Brush[]> cache = new Dictionary<string, Brush[]>(StringComparer.Ordinal);

        public static void Colors(string kind, out Brush bg, out Brush border, out Brush fg)
        {
            Brush[] hit;
            if (!cache.TryGetValue(kind ?? "", out hit))
            {
                string b, bo, f;
                switch (kind)
                {
                    case "update": b = "#2B5DB8"; bo = "#4C8DFF"; f = "#FFFFFF"; break;
                    case "link": b = "#EA580C"; bo = "#F59E0B"; f = "#FFFFFF"; break;
                    case "toggle-disable": b = "#2A2230"; bo = "#5A3A44"; f = "#E3A3AE"; break;
                    case "toggle-enable": b = "#17332B"; bo = "#2F6B57"; f = "#7FE0B8"; break;
                    case "revert": b = "#4A2A0E"; bo = "#E07B1F"; f = "#FFB25E"; break;
                    case "uninstall": b = "#361E22"; bo = "#6E333B"; f = "#FF9494"; break;
                    case "details": b = "#1B2A4A"; bo = "#3B5BDB"; f = "#CFE0FF"; break;
                    case "uptodate": b = "#23262E"; bo = "#343A46"; f = "#8A91A0"; break;
                    case "conflict": b = "#3A2A14"; bo = "#92400E"; f = "#FBBF24"; break;
                    default: b = "#272D3A"; bo = "#3D475C"; f = "#E6E8EE"; break;
                }
                var conv = new BrushConverter();
                hit = new[] { (Brush)conv.ConvertFromString(b), (Brush)conv.ConvertFromString(bo), (Brush)conv.ConvertFromString(f) };
                foreach (var br in hit) br.Freeze();
                cache[kind ?? ""] = hit;
            }
            bg = hit[0]; border = hit[1]; fg = hit[2];
        }

        // Applies the main-list gallery / mod menu button look: row colors + the global dark button template
        // (radius 6, hover/pressed/disabled triggers), semibold, cursor hand.
        public static void Apply(Button b, string kind)
        {
            if (b == null) return;
            Brush bg, bo, fg;
            Colors(kind, out bg, out bo, out fg);
            try { b.Style = UiThemeV1423.CreateDarkButtonStyle(); } catch { }
            b.Background = bg;
            b.BorderBrush = bo;
            b.Foreground = fg;
            b.BorderThickness = new Thickness(1);
            b.FontWeight = FontWeights.SemiBold;
            b.Cursor = Cursors.Hand;
        }

        public static void ApplyMenuSize(Button b)
        {
            if (b == null) return;
            b.Padding = new Thickness(9, 3, 9, 3);
            b.FontSize = 11.5;
        }


        static Brush HoverBrush(string hex)
        {
            var br = (Brush)new BrushConverter().ConvertFromString(hex);
            br.Freeze();
            return br;
        }

        static Style detailsRowStyle;
        static Style detailsToggleStyle;

        // Details-view row buttons (ActionButtonCol): radius 5, height 23, padding 8,2, font 11.5.
        public static Style DetailsRowStyle()
        {
            if (detailsRowStyle != null) return detailsRowStyle;
            var st = new Style(typeof(Button));
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            st.Setters.Add(new Setter(Button.TemplateProperty, tpl));
            detailsRowStyle = st;
            return st;
        }

        // Details-view Toggle column: pill radius 9, height 20, padding 7,0, font 10.5, hover border #9AA6BF.
        public static Style DetailsToggleStyle()
        {
            if (detailsToggleStyle != null) return detailsToggleStyle;
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
                "<Border CornerRadius='9' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></Setter.Value></Setter>" +
                "<Style.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='BorderBrush' Value='#9AA6BF'/></Trigger></Style.Triggers>" +
                "</Style>";
            detailsToggleStyle = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            return detailsToggleStyle;
        }

        public static void ApplyDetailsRow(Button b, string kind)
        {
            if (b == null) return;
            Brush bg, bo, fg;
            Colors(kind, out bg, out bo, out fg);
            bool toggle = kind == "toggle-disable" || kind == "toggle-enable";
            b.Style = toggle ? DetailsToggleStyle() : DetailsRowStyle();
            b.Background = bg; b.BorderBrush = bo; b.Foreground = fg;
            b.BorderThickness = new Thickness(1);
            b.FontWeight = FontWeights.SemiBold;
            b.Cursor = Cursors.Hand;
            if (!toggle)
            {
                string hoverKind = kind ?? "";
                Brush baseBg = bg, baseBorder = bo, baseFg = fg;
                b.MouseEnter += delegate
                {
                    if (hoverKind == "uninstall")
                    {
                        b.Background = HoverBrush("#5A262E");
                        b.Foreground = Brushes.White;
                    }
                    else if (hoverKind == "link")
                    {
                        b.Background = HoverBrush("#F97316");
                        b.BorderBrush = HoverBrush("#F97316");
                    }
                    else
                    {
                        b.Background = HoverBrush("#4C8DFF");
                        b.Foreground = Brushes.White;
                    }
                };
                b.MouseLeave += delegate { b.Background = baseBg; b.BorderBrush = baseBorder; b.Foreground = baseFg; };
            }
            if (toggle)
            {
                b.Padding = new Thickness(7, 0, 7, 0);
                b.Height = 20;
                b.MinWidth = 54;
                b.FontSize = 10.5;
            }
            else
            {
                b.Padding = new Thickness(8, 2, 8, 2);
                b.Height = 23;
                b.FontSize = 11.5;
            }
        }
        public static string KindForLabel(string label)
        {
            string t = (label ?? "").Trim();
            if (t.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) return "uninstall";
            if (t.StartsWith("Revert", StringComparison.OrdinalIgnoreCase)) return "revert";
            if (t.StartsWith("Link", StringComparison.OrdinalIgnoreCase)) return "link";
            if (t.Equals("Disable", StringComparison.OrdinalIgnoreCase)) return "toggle-disable";
            if (t.Equals("Enable", StringComparison.OrdinalIgnoreCase)) return "toggle-enable";
            if (t.StartsWith("Open File Location", StringComparison.OrdinalIgnoreCase)) return "details";
            if (t.StartsWith("Details", StringComparison.OrdinalIgnoreCase)) return "details";
            if (t.StartsWith("Conflicts", StringComparison.OrdinalIgnoreCase)) return "conflict";
            if (t.StartsWith("Update", StringComparison.OrdinalIgnoreCase)) return "default";
            return "default";
        }
    }

    // v2.1.18: user-linked sources (Link Source) stored on the PC: gamebanana_mods.json mappings and custom_sources.json.
    public static class UserLinkedSourceV2118
    {
        public static string UrlForFolder(string modDirOrName)
        {
            try
            {
                string folder = (modDirOrName ?? "").TrimEnd('\\', '/');
                if (folder.IndexOf('\\') >= 0 || folder.IndexOf('/') >= 0) folder = Path.GetFileName(folder);
                if (folder.Length == 0) return "";
                try
                {
                    GbModMapping map;
                    if (GameBananaClient.LoadMappings().TryGetValue(folder, out map) && map != null)
                    {
                        if (BrowserLinks.IsWebUrl(map.Url)) return map.Url.Trim();
                        if (!string.IsNullOrEmpty(map.ModId) && Regex.IsMatch(map.ModId, @"^\d+$")) return "https://gamebanana.com/mods/" + map.ModId;
                    }
                }
                catch { }
                try
                {
                    var custom = SourceLinks.LoadCustom();
                    foreach (var kv in custom)
                    {
                        string k = kv.Key ?? "";
                        bool match = string.Equals(k, folder, StringComparison.OrdinalIgnoreCase)
                            || k.EndsWith("/" + folder, StringComparison.OrdinalIgnoreCase)
                            || k.EndsWith("\\" + folder, StringComparison.OrdinalIgnoreCase);
                        if (!match || kv.Value == null) continue;
                        string repo = (kv.Value.Repo ?? "").Trim();
                        if (repo.Length == 0) continue;
                        if (BrowserLinks.IsWebUrl(repo)) return repo;
                        if (Regex.IsMatch(repo, @"^[^/\s]+/[^/\s]+$")) return "https://github.com/" + repo;
                    }
                }
                catch { }
            }
            catch { }
            return "";
        }
    }

    // v2.1.18: which stage a music track belongs to (never repeats one arbitrary stage for all tracks in a multi-stage pack).
    public static class TrackStageV2118
    {
        static readonly string[][] Aliases = {
            new[] { "pupupuland", "kirby_pupupu64" }, new[] { "greengreens", "kirby_pupupu64" }, new[] { "gourmetrace", "kirby_pupupu64" },
            new[] { "dededeounotheme", "kirby_pupupu64" }, new[] { "dreamland", "kirby_pupupu64" }, new[] { "fountainofdreams", "kirby_fountain" },
            new[] { "halberd", "kirby_halberd" },
            new[] { "pokemonstadiumkingin", "poke_stadium2" }, new[] { "pekemonstadiumkingin", "poke_stadium2" }, new[] { "pokemonstadium2", "poke_stadium2" },
            new[] { "pokemonstadium", "poke_stadium" }, new[] { "pokemonakuukan", "poke_tengam" }, new[] { "kalos", "poke_kalos" },
            new[] { "pokemonleague", "poke_yamabuki" }, new[] { "saffron", "poke_yamabuki" },
            new[] { "peachjyoujoku", "mario_castle64" }, new[] { "peachcastle", "mario_castle64" }, new[] { "mushroomkingdom", "mario_castle64" },
            new[] { "rainbowcruise", "mario_rainbow" }, new[] { "delfino", "mario_dolpic" }, new[] { "luigismansion", "mario_mansion" },
            new[] { "mariocircuit", "mario_circuit" }, new[] { "newdonk", "mario_newdonk" }, new[] { "3dland", "mario_3dland" },
            new[] { "senjyou", "battlefield" }, new[] { "battlefield", "battlefield" }, new[] { "smallbattlefield", "battlefield_s" },
            new[] { "bigbattlefield", "battlefield_l" }, new[] { "shuuten", "end" }, new[] { "finaldestination", "end" },
            new[] { "fourside", "mother_fourside" }, new[] { "onett", "mother_onett" }, new[] { "newpork", "mother_newpork" },
            new[] { "greatbay", "zelda_greatbay" }, new[] { "hyrule", "zelda_hyrule" }, new[] { "temple", "zelda_temple" },
            new[] { "pirateship", "zelda_pirate" }, new[] { "bridgeofeldin", "zelda_oldin" }, new[] { "gerudo", "zelda_gerudo" },
            new[] { "greatplateau", "zelda_tower" }, new[] { "skyloft", "skyward_skyloft" }, new[] { "spirittrain", "zelda_train" },
            new[] { "greenhill", "sonic_greenhill" }, new[] { "bigblue", "fzero_bigblue" }, new[] { "mutecity", "fzero_mutecity" },
            new[] { "porttown", "fzero_porttown" }, new[] { "lylat", "fox_lylatcruise" }, new[] { "corneria", "fox_corneria" },
            new[] { "75m", "75m" }, new[] { "kongo", "dk_lodge" }, new[] { "junglehijinx", "dk_lodge" },
            new[] { "brinstar", "metroid_zebes" }, new[] { "norfair", "metroid_zebes" },
            new[] { "yoshisisland", "yoshi_story" }, new[] { "yoshistory", "yoshi_story" },
            new[] { "smashville", "village_smashville" }, new[] { "townandcity", "village_city" }, new[] { "tortimer", "animal_island" },
            new[] { "townmain", "village_smashville" },
            new[] { "skyworld", "pit_skyworld" }, new[] { "castleseige", "fe_siege" }, new[] { "coliseum", "fe_colloseum" },
            new[] { "arenaferox", "fe_arena" }, new[] { "garreg", "fe_shrine" }, new[] { "summit", "ice_top" },
            new[] { "boxingring", "boxing_ring" }, new[] { "moray", "spla_parking" }, new[] { "urchin", "spla_parking" },
            new[] { "shadowmoses", "mg_shadowmoses" }, new[] { "warioware", "wario_madein" }, new[] { "gamer", "wario_gamer" },
            new[] { "pacland", "pacman_pacland" }, new[] { "pacmaze", "pacman_pacmaze" }, new[] { "suzaku", "street_fight" },
            new[] { "umbra", "bayonetta_clocktower" }, new[] { "midgar", "ff_midgar" }, new[] { "northerncave", "ff_cave" },
            new[] { "mementos", "jack_mementoes" }, new[] { "spiralmountain", "buddy_spiral" }, new[] { "kingoffighters", "dolly_stadium" },
            new[] { "minecraft", "pickel_world" }, new[] { "hollowbastion", "trail_castle" }, new[] { "dracula", "dracula_castle" },
            new[] { "trainingmode", "training" }, new[] { "training", "training" }
        };

        static string Norm(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9]+", ""); }

        // Stage codename for a track, or "" when the track has no stage link (menu / title / ending / unknown).
        public static string StageForTrack(BgmTrackV1514 t)
        {
            if (t == null) return "";
            try
            {
                string fp = (t.FilePath ?? "").Replace('/', '\\');
                var pm = Regex.Match(fp, @"\\stage\\([^\\]+)\\", RegexOptions.IgnoreCase);
                if (pm.Success) return pm.Groups[1].Value;

                string id = (t.TrackId ?? "").ToLowerInvariant();
                if (id.Length == 0 && !string.IsNullOrEmpty(t.FilePath)) id = Path.GetFileNameWithoutExtension(t.FilePath).ToLowerInvariant();
                string nid = Norm(id);
                string song = (t.SongName ?? "").ToLowerInvariant();

                // Menu / title / results / ending / character select / victory tracks have no stage.
                if (id.Contains("menu") || id.Contains("title") || id.Contains("ending") || id.Contains("result") || id.Contains("howtoplay")
                    || id.Contains("characterselect") || id.Contains("shop") || id.Contains("bonusstage") || id.Contains("simulationstage")
                    || id.Contains("maintheme") || id.StartsWith("z", StringComparison.Ordinal)
                    || song.Contains("menu") || song.Contains("title") || song.Contains("victory") || song.Contains("result"))
                    return "";

                var stages = ThumbFallbackV217.StageFoldersOfModV2116(t.ModPath);

                // Stage codename appearing directly in the track id (prefer stages the mod actually contains).
                foreach (string s in stages.OrderByDescending(x => x.Length))
                {
                    string ns = Norm(s);
                    if (ns.Length >= 4 && nid.Contains(ns)) return s;
                }

                string alias = "";
                int aliasLen = 0;
                foreach (var a in Aliases)
                {
                    string frag = Norm(a[0]);
                    if (frag.Length >= 3 && nid.Contains(frag) && frag.Length > aliasLen) { alias = a[1]; aliasLen = frag.Length; }
                }
                if (alias.Length > 0)
                {
                    foreach (string s in stages)
                        if (string.Equals(s, alias, StringComparison.OrdinalIgnoreCase)) return s;
                    return alias;
                }

                // Single-stage mod only: a multi-stage pack NEVER falls back to its first alphabetical stage folder.
                var real = stages.Where(s => !s.StartsWith("resultstage", StringComparison.OrdinalIgnoreCase)).ToList();
                if (real.Count == 1) return real[0];
                if (real.Count == 0 && stages.Count > 0) return stages[0];
                return "";
            }
            catch { return ""; }
        }
    }

    // v2.1.18: shared audio discovery & clear player status messages (no silent failures).
    public static class SoundAudioDiscoveryV2118
    {
        public static readonly string[] PlayableExts = { ".nus3audio", ".wav", ".mp3", ".ogg", ".lopus", ".bfstm", ".bwav", ".idsp", ".brstm" };

        // v2.1.19 (Eric): audio file types the scanner recognizes, including .nus3bank companion banks.
        public static readonly string[] RecognizedAudioExtsV2119 = { ".nus3audio", ".nus3bank", ".wav", ".mp3", ".ogg", ".lopus", ".bfstm", ".bwav", ".idsp", ".brstm", ".bcstm" };

        // True when the mod folder contains at least one recognized audio file anywhere (renamed stream folders, root .wav, bank companions).
        public static bool ModHasAnyAudioV2119(string modDir)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return false;
                foreach (string f in Directory.GetFiles(modDir, "*", SearchOption.AllDirectories))
                {
                    string e = (Path.GetExtension(f) ?? "").ToLowerInvariant();
                    for (int i = 0; i < RecognizedAudioExtsV2119.Length; i++) if (e == RecognizedAudioExtsV2119[i]) return true;
                }
            }
            catch { }
            return false;
        }

        public static bool IsPlayableAudioFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string e = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            for (int i = 0; i < PlayableExts.Length; i++) if (e == PlayableExts[i]) return true;
            return false;
        }

        // Finds the best playable audio file inside a mod folder (preferring .nus3audio over .nus3bank).
        public static string FindBestAudioInMod(string modDir, out string note)
        {
            note = "";
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir))
            {
                note = "No playable audio in this mod";
                return "";
            }
            try
            {
                var found = new List<string>();
                var banks = new List<string>();
                foreach (string f in Directory.GetFiles(modDir, "*", SearchOption.AllDirectories))
                {
                    string ext = (Path.GetExtension(f) ?? "").ToLowerInvariant();
                    if (IsPlayableAudioFile(f)) found.Add(f);
                    else if (ext == ".nus3bank") banks.Add(f);
                }
                if (found.Count > 0)
                {
                    // Prefer active stream;/sound/bgm or sound/bgm .nus3audio, then sound/bank .nus3audio, then any other playable file.
                    string best = found
                        .OrderBy(f => RankAudio(modDir, f))
                        .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                        .First();
                    return best;
                }
                if (banks.Count > 0)
                {
                    note = "Unsupported format: .nus3bank only (metadata bank, no .nus3audio stream)";
                    return "";
                }
            }
            catch { }
            note = "No playable audio in this mod";
            return "";
        }

        static int RankAudio(string modDir, string path)
        {
            string rel = path.Length > modDir.Length ? path.Substring(modDir.Length).TrimStart('\\', '/').Replace('\\', '/').ToLowerInvariant() : path.ToLowerInvariant();
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            if (rel.StartsWith("stream;/sound/bgm/", StringComparison.Ordinal) || rel.StartsWith("sound/bgm/", StringComparison.Ordinal)) return 0;
            if (rel.StartsWith("sound/bank/", StringComparison.Ordinal) && ext == ".nus3audio") return 1;
            if (ext == ".nus3audio") return 2;
            if (ext == ".wav" || ext == ".mp3") return 3;
            return 4;
        }
    }

    // v2.1.18: Sounds Mod Manager thumbnail resolver, same chain as the main mod list.
    // Order: user Link Source -> own preview / in-mod picker -> source discovery / GameBanana -> vanilla stage -> neutral card.
    public static class SoundsThumbResolverV2118
    {
        public static string LastKindForTest = "";
        public static readonly DependencyProperty KindProperty = DependencyProperty.RegisterAttached("KindV2118", typeof(string), typeof(SoundsThumbResolverV2118), new PropertyMetadata(""));


        public static string StageForSfx(SfxEntryV217 e)
        {
            try
            {
                if (e == null) return "";
                var sdirs = ThumbFallbackV217.StageFoldersOfModV2116(e.ModPath);
                var real = sdirs.Where(x => !x.StartsWith("resultstage", StringComparison.OrdinalIgnoreCase)).ToList();
                if (real.Count == 1) return real[0];
                if (real.Count == 0 && sdirs.Count > 0) return sdirs[0];
                // Multi-stage pack: stage SFX file names can carry the stage id (se_stage_<id>).
                string fn = Path.GetFileNameWithoutExtension(e.SampleFile ?? "").ToLowerInvariant();
                foreach (string st in sdirs.OrderByDescending(x => x.Length))
                    if (st.Length >= 3 && fn.Contains(st.ToLowerInvariant())) return st;
            }
            catch { }
            return "";
        }
        public static Border MakeThumb(string modDir, string modName, string stageFolder, bool perTrack, double w, double h)
        {
            string linked = UserLinkedSourceV2118.UrlForFolder(modDir);
            // Keep the existing stage thumbnail pipeline (background decode, labels, hover, online fallback).
            var box = StageThumbnailsV190.MakeBox(modDir, modName, stageFolder ?? "", linked, null);
            box.Width = w; box.Height = h;
            bool results = (stageFolder ?? "").StartsWith("resultstage", StringComparison.OrdinalIgnoreCase);
            bool noStageTrack = perTrack && string.IsNullOrEmpty(stageFolder);
            if (linked.Length > 0 || results || noStageTrack || !perTrack)
            {
                var job = new Job { Box = box, ModDir = modDir ?? "", ModName = modName ?? "", Stage = stageFolder ?? "", PerTrack = perTrack };
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { Work(job); });
            }
            else box.SetValue(KindProperty, "scoped");
            return box;
        }

        sealed class Job { public Border Box; public string ModDir, ModName, Stage; public bool PerTrack; }

        public static StageThumbV190 Resolve(string modDir, string modName, string stageFolder, bool perTrack, out string kind)
        {
            kind = "";
            try
            {
                string linked = UserLinkedSourceV2118.UrlForFolder(modDir);
                if (linked.Length > 0 && linked.IndexOf("gamebanana.com", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var lt = ThumbFallbackV217.ResolveModPreview(modDir, modName, linked);
                    if (lt != null && lt.Image != null) { kind = "linked"; return lt; }
                }

                bool results = (stageFolder ?? "").StartsWith("resultstage", StringComparison.OrdinalIgnoreCase);

                if (!string.IsNullOrEmpty(stageFolder) && !results)
                {
                    var scoped = StageThumbnailsV190.ResolveScopedOnlyV217(modDir, stageFolder);
                    if (scoped != null && scoped.Image != null && !ThumbFallbackV217.IsMostlyDarkV2115(scoped.Image))
                    { kind = "scoped"; return scoped; }
                }

                if (perTrack && string.IsNullOrEmpty(stageFolder))
                {
                    var own = OwnPreview(modDir);
                    if (own != null) { kind = "preview"; return own; }
                    string disc0 = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(modDir, modName);
                    if (!string.IsNullOrEmpty(disc0))
                    {
                        var ot = ThumbFallbackV217.ResolveModPreview(modDir, modName, disc0);
                        if (ot != null && ot.Image != null) { kind = "discovered"; return ot; }
                    }
                    kind = "musiccard";
                    return null;
                }

                if (!perTrack)
                {
                    var own2 = OwnPreview(modDir);
                    if (own2 != null && !results) { kind = "preview"; return own2; }
                    if (!results)
                    {
                        string lp;
                        var picked = ModImagePickerV2117.PickBestLocalImage(modDir, false, out lp);
                        if (picked != null) { kind = "picker"; return new StageThumbV190 { Image = picked, SourcePath = lp }; }
                    }
                    string disc = ModSourceDiscoveryV2117.ResolveSourceUrlForMod(modDir, modName);
                    if (!string.IsNullOrEmpty(disc))
                    {
                        var ot = ThumbFallbackV217.ResolveModPreview(modDir, modName, disc);
                        if (ot != null && ot.Image != null) { kind = "discovered"; return ot; }
                    }
                }

                string st = stageFolder ?? "";
                if (st.Length == 0 && !perTrack) st = ThumbFallbackV217.MainListStageIdV2116(modDir);
                if (st.Length > 0)
                {
                    var v = ThumbFallbackV217.VanillaStageV217(st);
                    if (v != null && v.Image != null) { kind = st.StartsWith("resultstage", StringComparison.OrdinalIgnoreCase) ? "neutral-results" : "vanilla"; return v; }
                    BitmapSource card = st.StartsWith("resultstage", StringComparison.OrdinalIgnoreCase) ? ThumbFallbackV217.NeutralResultsCardV2115() : ThumbFallbackV217.NeutralStageCardV2115(st);
                    if (card != null) { kind = "neutral"; return new StageThumbV190 { Image = card, SourcePath = "vanilla-card:" + st, Label = "Base Stage" }; }
                }
                if (results)
                {
                    var nr = ThumbFallbackV217.NeutralResultsCardV2115();
                    if (nr != null) { kind = "neutral-results"; return new StageThumbV190 { Image = nr, SourcePath = "vanilla-card:resultstage", Label = "Base Stage" }; }
                }
            }
            catch { }
            kind = "none";
            return null;
        }

        static StageThumbV190 OwnPreview(string modDir)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return null;
                foreach (string n in new[] { "preview.png", "preview.jpg", "preview.jpeg", "preview.webp", "Preview.png", "Preview.webp" })
                {
                    string p = Path.Combine(modDir, n);
                    if (!File.Exists(p)) continue;
                    var bmp = ModThumbnailsV161.LoadNoLock(p);
                    if (bmp == null) { try { bmp = ImageLightbox.DecodeFull(File.ReadAllBytes(p)); } catch { bmp = null; } }
                    if (bmp != null && !ThumbFallbackV217.IsMostlyDarkV2115(bmp))
                        return new StageThumbV190 { Image = bmp, SourcePath = p };
                }
            }
            catch { }
            return null;
        }

        static void Work(Job job)
        {
            string kind;
            var t = Resolve(job.ModDir, job.ModName, job.Stage, job.PerTrack, out kind);
            LastKindForTest = kind;
            BitmapSource bmp = t != null ? t.Image : null;
            try
            {
                job.Box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(delegate
                {
                    if (bmp != null)
                    {
                        ThumbFallbackV217.PutImage(job.Box, bmp, ":image");
                        job.Box.Tag = "StageModThumbV161:image";
                        job.Box.DataContext = t;
                        job.Box.SetValue(SoundsThumbResolverV2118.KindProperty, kind);
                        if (t != null && t.Label == "Base Stage") ThumbFallbackV217.AddBaseBadge(job.Box);
                    }
                    else
                    {
                        var card = ThumbFallbackV217.StyledCard(job.ModName, "", "\u266A");
                        // v2.1.19: detach the card content first; assigning card.Child while it still belongs to the card
                        // threw "Specified element is already the logical child of another element".
                        var inner = card.Child;
                        card.Child = null;
                        if (inner != null) job.Box.Child = inner;
                        job.Box.Tag = "StageModThumbV161:stageplaceholder";
                        job.Box.SetValue(SoundsThumbResolverV2118.KindProperty, "musiccard");
                    }
                }));
            }
            catch { }
        }
    }
}
