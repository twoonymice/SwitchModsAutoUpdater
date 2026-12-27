using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    // v1.8.1: Contextual prominence thumbnail scoring engine.
    // Infers mod archetype from folder name + directory structure, collects all
    // candidate images across mod + packaging roots, rejects technical maps /
    // tiny UI widgets / raw font glyph atlases, and ranks every candidate using
    // header-only dimensions + contextual cues so the most representative image
    // is always chosen (or "" for a clean placeholder when no candidate passes).
    public enum ModThumbArchetypeV181
    {
        Stage,
        ArenaBg,
        CssOrRoster,
        Font,
        TitleOrMenuUi,
        Fighter,
        AudioOrOther
    }

    public sealed class ThumbCandidateV181
    {
        public string Path;
        public string RelativePath;
        public int Tier;
        public int Width;
        public int Height;
        public double Score;
        public string Reason;
    }

    public static class ThumbProminenceScorerV181
    {
        public const double MinQualityScoreV181 = 250.0;
        public const string ScorerVersionMarkerV181 = "v181";

        static readonly string[] TechnicalMapSuffixes = {
            "_nor", "_nrm", "_normal", "_prm", "_emi", "_emissive", "_met", "_metal",
            "_ao", "_occ", "_msk", "_mask", "_lut", "_env", "_cubemap", "_shd", "_shadow",
            "_spec", "_rough", "_disp", "_height", "_bump", "_alpha", "_grad", "_noise",
            "_fog", "_dust", "_flare", "_lens", "_particle", "_efx", "_ramp", "_1d"
        };

        static readonly string[] WidgetRejectTokens = {
            "cursor", "arrow", "btn", "button", "dot", "line", "bar", "trim", "border",
            "frame_corner", "scroll", "slider", "tick", "check", "glyph", "font_",
            "num_", "digit", "char_map"
        };

        static readonly string[] ExplicitPreviewNames = {
            "preview", "thumb", "thumbnail", "banner", "cover", "screenshot", "showcase"
        };

        static readonly string[] PreviewSubdirs = {
            "preview", "previews", "screenshots", "screenshot", "thumb", "thumbs", "images", "media"
        };

        static readonly string[] StageHeroCues = {
            "_col", "_dif", "_albedo", "_base", "bg", "sky", "backdrop", "stage",
            "main", "emblem", "logo", "banner", "screen", "monitor"
        };

        static readonly string[] StagePropPenalties = {
            "prop", "misc", "decal", "tile", "detail", "effect", "light",
            "water", "tree", "grass", "rock", "leaf"
        };

        static readonly string[] RasterExts = { ".png", ".jpg", ".jpeg", ".bmp", ".webp" };

        public static bool IsRasterImageExt(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            for (int i = 0; i < RasterExts.Length; i++)
                if (ext == RasterExts[i]) return true;
            return false;
        }

        public static bool IsCandidateExt(string path)
        {
            return IsRasterImageExt(path) || ExpandedThumbDiscoveryV17136.IsTextureExt(path);
        }

        public static ModThumbArchetypeV181 InferArchetype(string modDir, string modName, bool preferStage, string hintName)
        {
            string label = ((modName ?? "") + " " + (string.IsNullOrEmpty(modDir) ? "" : Path.GetFileName(modDir.TrimEnd('\\', '/')))).ToLowerInvariant();
            bool hasStageDir = false, hasStageUi = false, hasArenaUi = false, hasFontDir = false;
            bool hasCssLayout = false, hasTitleMenuUi = false, hasFighterDir = false, hasCharaUi = false;
            bool hasStagePrc = false;
            int distinctCharaIds = 0;

            if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir))
            {
                try
                {
                    var roots = ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir);
                    foreach (string root in roots)
                    {
                        if (Directory.Exists(Path.Combine(root, "stage"))) hasStageDir = true;
                        if (Directory.Exists(Path.Combine(root, "ui", "replace", "stage"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace_patch", "stage")))
                            hasStageUi = true;
                        if (Directory.Exists(Path.Combine(root, "ui", "replace", "arena"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace_patch", "arena")))
                            hasArenaUi = true;
                        if (Directory.Exists(Path.Combine(root, "ui", "font")))
                            hasFontDir = true;
                        if (Directory.Exists(Path.Combine(root, "ui", "layout", "patch", "chara_select"))
                            || Directory.Exists(Path.Combine(root, "ui", "layout", "chara_select"))
                            || Directory.Exists(Path.Combine(root, "ui", "layout", "css_bg")))
                            hasCssLayout = true;
                        if (Directory.Exists(Path.Combine(root, "ui", "replace", "title"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace_patch", "title"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace", "result"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace_patch", "result"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace", "menu"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace_patch", "menu"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace", "common"))
                            || Directory.Exists(Path.Combine(root, "ui", "replace_patch", "common"))
                            || Directory.Exists(Path.Combine(root, "ui", "layout")))
                            hasTitleMenuUi = true;
                        if (Directory.Exists(Path.Combine(root, "fighter")))
                            hasFighterDir = true;
                        string charaDir = Path.Combine(root, "ui", "replace", "chara");
                        string charaPatchDir = Path.Combine(root, "ui", "replace_patch", "chara");
                        if (Directory.Exists(charaDir) || Directory.Exists(charaPatchDir))
                        {
                            hasCharaUi = true;
                            try
                            {
                                string checkDir = Directory.Exists(charaDir) ? charaDir : charaPatchDir;
                                string[] sub = Directory.GetDirectories(checkDir);
                                if (sub.Length > 0)
                                {
                                    var fighters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                    foreach (string sd in sub)
                                    {
                                        string[] fs = Directory.GetFiles(sd);
                                        for (int k = 0; k < fs.Length && k < 80; k++)
                                        {
                                            Match m = Regex.Match(Path.GetFileNameWithoutExtension(fs[k]), @"chara_\d+_([a-z0-9]+)_", RegexOptions.IgnoreCase);
                                            if (m.Success) fighters.Add(m.Groups[1].Value);
                                        }
                                    }
                                    if (fighters.Count > distinctCharaIds) distinctCharaIds = fighters.Count;
                                }
                            }
                            catch { }
                        }
                    }
                    if (!hasStagePrc)
                    {
                        var hints = StageDbPrcXmlV180.ExtractStageHints(modDir);
                        if (hints != null && hints.Count > 0) hasStagePrc = true;
                    }
                }
                catch { }
            }

            if (preferStage || hasStageUi || hasStagePrc || (hasStageDir && !hasFighterDir))
                return ModThumbArchetypeV181.Stage;
            if (hasArenaUi || ContainsWord(label, "arena"))
                return ModThumbArchetypeV181.ArenaBg;
            if (hasFontDir || ContainsWord(label, "font") || ContainsWord(label, "fonts"))
                return ModThumbArchetypeV181.Font;
            if (hasCssLayout || distinctCharaIds >= 6
                || ContainsWord(label, "css") || label.Contains("chara_select") || label.Contains("chara select")
                || label.Contains("character select") || ContainsWord(label, "roster"))
                return ModThumbArchetypeV181.CssOrRoster;
            if (hasTitleMenuUi && !hasFighterDir && !hasCharaUi)
                return ModThumbArchetypeV181.TitleOrMenuUi;
            if (!string.IsNullOrEmpty(hintName) || hasFighterDir || hasCharaUi)
                return ModThumbArchetypeV181.Fighter;
            if (hasTitleMenuUi || ContainsWord(label, "title") || ContainsWord(label, "menu")
                || ContainsWord(label, "result") || ContainsWord(label, "hud") || ContainsWord(label, "ui"))
                return ModThumbArchetypeV181.TitleOrMenuUi;
            if (ContainsWord(label, "stage") || ContainsWord(label, "battlefield") || label.Contains("final destination"))
                return ModThumbArchetypeV181.Stage;
            return ModThumbArchetypeV181.AudioOrOther;
        }

        static bool ContainsWord(string haystack, string word)
        {
            if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(word)) return false;
            return Regex.IsMatch(haystack, @"(^|[^a-z0-9])" + Regex.Escape(word) + @"($|[^a-z0-9])", RegexOptions.IgnoreCase);
        }

        // Fast header-only dimension reader for .bntx, .nutexb, .png, .jpg/.jpeg, .bmp, and fallback BitmapDecoder.
        public static bool TryGetCandidateDimensions(string path, out int width, out int height)
        {
            width = 0; height = 0;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                if (ExpandedThumbDiscoveryV17136.IsTextureExt(path))
                    return ExpandedThumbDiscoveryV17136.TryGetAnyTextureDimensions(path, out width, out height);

                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".png")
                {
                    using (var fs = File.OpenRead(path))
                    {
                        byte[] hdr = new byte[24];
                        if (fs.Read(hdr, 0, 24) == 24
                            && hdr[0] == 0x89 && hdr[1] == 0x50 && hdr[2] == 0x4E && hdr[3] == 0x47)
                        {
                            width = (hdr[16] << 24) | (hdr[17] << 16) | (hdr[18] << 8) | hdr[19];
                            height = (hdr[20] << 24) | (hdr[21] << 16) | (hdr[22] << 8) | hdr[23];
                            if (width > 0 && height > 0) return true;
                        }
                    }
                }
                else if (ext == ".bmp")
                {
                    using (var fs = File.OpenRead(path))
                    {
                        byte[] hdr = new byte[26];
                        if (fs.Read(hdr, 0, 26) == 26 && hdr[0] == 'B' && hdr[1] == 'M')
                        {
                            width = BitConverter.ToInt32(hdr, 18);
                            height = Math.Abs(BitConverter.ToInt32(hdr, 22));
                            if (width > 0 && height > 0) return true;
                        }
                    }
                }
                using (var fs = File.OpenRead(path))
                {
                    var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
                    if (dec.Frames.Count > 0)
                    {
                        width = dec.Frames[0].PixelWidth;
                        height = dec.Frames[0].PixelHeight;
                        return width > 0 && height > 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool IsTechnicalMapName(string stemLower)
        {
            if (string.IsNullOrEmpty(stemLower)) return false;
            for (int i = 0; i < TechnicalMapSuffixes.Length; i++)
            {
                string suf = TechnicalMapSuffixes[i];
                if (stemLower.EndsWith(suf, StringComparison.Ordinal)
                    || stemLower.Contains(suf + "_")
                    || stemLower.Contains(suf + "-")
                    || stemLower.Contains(suf + "."))
                    return true;
            }
            return false;
        }

        public static bool IsWidgetRejectName(string stemLower)
        {
            if (string.IsNullOrEmpty(stemLower)) return false;
            for (int i = 0; i < WidgetRejectTokens.Length; i++)
            {
                string tok = WidgetRejectTokens[i];
                if (tok.EndsWith("_", StringComparison.Ordinal))
                {
                    if (stemLower.StartsWith(tok, StringComparison.Ordinal) || stemLower.Contains("_" + tok) || stemLower.Contains("-" + tok))
                        return true;
                }
                else
                {
                    if (ContainsWord(stemLower, tok)) return true;
                }
            }
            return false;
        }

        static bool IsExplicitPreviewName(string stemLower)
        {
            for (int i = 0; i < ExplicitPreviewNames.Length; i++)
            {
                string n = ExplicitPreviewNames[i];
                if (stemLower == n || stemLower.StartsWith(n + "_", StringComparison.Ordinal) || stemLower.StartsWith(n + "-", StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        static List<string> ExtractNameTokens(string modDir, string modName, string hintName)
        {
            var tokens = new List<string>();
            string raw = (modName ?? "") + " " + (hintName ?? "") + " "
                + (string.IsNullOrEmpty(modDir) ? "" : Path.GetFileName(modDir.TrimEnd('\\', '/')));
            foreach (Match m in Regex.Matches(raw.ToLowerInvariant(), @"[a-z0-9]{3,}"))
            {
                string v = m.Value;
                if (v == "mod" || v == "mods" || v == "the" || v == "and" || v == "for" || v == "ssbu" || v == "smash" || v == "stage" || v == "pack" || v == "custom")
                    continue;
                if (!tokens.Contains(v)) tokens.Add(v);
            }
            return tokens;
        }

        public static List<ThumbCandidateV181> CollectAndScoreCandidates(
            string modDir, string modName, bool preferStage, string hintName, string hintSlot, out ModThumbArchetypeV181 archetype)
        {
            ModThumbArchetypeV181 arch = InferArchetype(modDir, modName, preferStage, hintName);
            archetype = arch;
            var results = new List<ThumbCandidateV181>();
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return results;

            string fullMod = Path.GetFullPath(modDir).TrimEnd('\\', '/');
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var prcStageHints = new List<string>();
            try
            {
                var h = StageDbPrcXmlV180.ExtractStageHints(modDir);
                if (h != null) prcStageHints.AddRange(h);
            }
            catch { }
            var nameTokens = ExtractNameTokens(modDir, modName, hintName);

            Action<string, int> addCandidate = (filePath, forcedTier) =>
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
                if (!seen.Add(filePath)) return;
                string fn = Path.GetFileName(filePath);
                if (fn.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)) return;
                if (!IsCandidateExt(filePath)) return;

                string rel = filePath.Length > fullMod.Length && filePath.StartsWith(fullMod, StringComparison.OrdinalIgnoreCase)
                    ? filePath.Substring(fullMod.Length).TrimStart('\\', '/')
                    : fn;
                string relSlash = "/" + rel.Replace('\\', '/').ToLowerInvariant();
                string stem = Path.GetFileNameWithoutExtension(fn).ToLowerInvariant();

                // Hard rejections (never apply to explicit Tier 1 mod-root preview files)
                if (forcedTier != 1)
                {
                    if (relSlash.Contains("/ui/font/") || relSlash.Contains("/font/"))
                        return;
                    if (IsTechnicalMapName(stem))
                        return;
                    if (IsWidgetRejectName(stem))
                        return;
                }

                int w, h;
                bool hasDims = TryGetCandidateDimensions(filePath, out w, out h);
                if (hasDims)
                {
                    if (w < 64 || h < 64) return;
                    double aspect = Math.Max(w, h) / (double)Math.Min(w, h);
                    if (aspect > 6.0) return;
                }

                double score = double.NegativeInfinity;
                string reason = "";

                if (forcedTier == 1)
                {
                    score = 1000.0;
                    reason = "tier1_preview";
                    if (IsExplicitPreviewName(stem)) { score += 120.0; reason = "tier1_explicit_preview"; }
                    if (hasDims) score += Math.Log((double)w * h, 2.0) * 4.0;
                }
                else if (forcedTier == 2)
                {
                    score = 700.0;
                    reason = "tier2_ui";
                    bool isStageUi = relSlash.Contains("/ui/replace/stage/") || relSlash.Contains("/ui/replace_patch/stage/");
                    bool isArenaUi = relSlash.Contains("/ui/replace/arena/") || relSlash.Contains("/ui/replace_patch/arena/");
                    bool isCharaUi = relSlash.Contains("/ui/replace/chara/") || relSlash.Contains("/ui/replace_patch/chara/");
                    bool isTitleMenuUi = relSlash.Contains("/ui/replace/title/") || relSlash.Contains("/ui/replace_patch/title/")
                        || relSlash.Contains("/ui/replace/result/") || relSlash.Contains("/ui/replace_patch/result/")
                        || relSlash.Contains("/ui/replace/menu/") || relSlash.Contains("/ui/replace_patch/menu/")
                        || relSlash.Contains("/ui/replace/common/") || relSlash.Contains("/ui/replace_patch/common/");
                    bool isLayoutUi = relSlash.Contains("/ui/layout/");

                    if (arch == ModThumbArchetypeV181.Stage)
                    {
                        if (isStageUi || stem.StartsWith("stage_", StringComparison.Ordinal))
                        {
                            if (relSlash.Contains("/stage_2/") || stem.StartsWith("stage_2_", StringComparison.Ordinal)) { score += 300.0; reason = "tier2_stage_2"; }
                            else if (relSlash.Contains("/stage_3/") || stem.StartsWith("stage_3_", StringComparison.Ordinal)) { score += 220.0; reason = "tier2_stage_3"; }
                            else if (relSlash.Contains("/stage_4/") || stem.StartsWith("stage_4_", StringComparison.Ordinal)) { score += 180.0; reason = "tier2_stage_4"; }
                            else if (relSlash.Contains("/stage_1/") || stem.StartsWith("stage_1_", StringComparison.Ordinal)) { score += 110.0; reason = "tier2_stage_1"; }
                            else if (relSlash.Contains("/stage_0/") || stem.StartsWith("stage_0_", StringComparison.Ordinal)) { score += 60.0; reason = "tier2_stage_0"; }
                            else score += 40.0;

                            bool matchedHint = false;
                            for (int hi = 0; hi < prcStageHints.Count; hi++)
                                if (stem.Contains(prcStageHints[hi].ToLowerInvariant())) { matchedHint = true; break; }
                            if (!matchedHint)
                            {
                                for (int ti = 0; ti < nameTokens.Count; ti++)
                                    if (stem.Contains(nameTokens[ti])) { matchedHint = true; break; }
                            }
                            if (matchedHint) score += 180.0;
                        }
                        else if (isCharaUi)
                        {
                            score -= 250.0;
                        }
                        if (hasDims) score += Math.Log((double)w * h, 2.0) * 6.0;
                    }
                    else if (arch == ModThumbArchetypeV181.ArenaBg)
                    {
                        if (isArenaUi) { score += 260.0; reason = "tier2_arena_ui"; }
                        if (stem.Contains("arena_bg") || stem.Contains("arena") || stem.Contains("bg_") || stem.Contains("_bg") || stem.Contains("back") || stem.Contains("wallpaper"))
                            score += 160.0;
                        if (hasDims)
                        {
                            if (w >= 512) score += 90.0;
                            double asp = (double)w / Math.Max(1, h);
                            if (asp >= 1.4 && asp <= 2.1) score += 80.0;
                            score += Math.Log((double)w * h, 2.0) * 10.0;
                        }
                    }
                    else if (arch == ModThumbArchetypeV181.CssOrRoster)
                    {
                        if (stem.Contains("chara_select") || stem.Contains("css") || stem.Contains("roster")
                            || stem.Contains("bg") || stem.Contains("back") || stem.Contains("panel")
                            || stem.Contains("banner") || stem.Contains("wallpaper")
                            || relSlash.Contains("/chara_select/") || relSlash.Contains("/css_bg/"))
                        {
                            score += 220.0;
                            reason = "tier2_css_hero";
                        }
                        if (isLayoutUi) score += 40.0;
                        if (hasDims)
                        {
                            score += Math.Log((double)w * h, 2.0) * 18.0;
                            int maxD = Math.Max(w, h);
                            if (maxD >= 512) score += 120.0;
                            else if (maxD <= 128) score -= 120.0;
                        }
                    }
                    else if (arch == ModThumbArchetypeV181.TitleOrMenuUi)
                    {
                        if (isTitleMenuUi || isLayoutUi) { score += 240.0; reason = "tier2_title_menu"; }
                        if (stem.Contains("title") || stem.Contains("logo") || stem.Contains("bg")
                            || stem.Contains("hero") || stem.Contains("banner") || stem.Contains("result")
                            || stem.Contains("menu") || stem.Contains("wallpaper"))
                            score += 140.0;
                        if (hasDims)
                        {
                            score += Math.Log((double)w * h, 2.0) * 14.0;
                            if (Math.Max(w, h) >= 512) score += 80.0;
                        }
                    }
                    else if (arch == ModThumbArchetypeV181.Fighter)
                    {
                        if (isCharaUi || stem.StartsWith("chara_", StringComparison.Ordinal))
                        {
                            if (relSlash.Contains("/chara_1/") || stem.StartsWith("chara_1_", StringComparison.Ordinal)) { score += 240.0; reason = "tier2_chara_1"; }
                            else if (relSlash.Contains("/chara_3/") || stem.StartsWith("chara_3_", StringComparison.Ordinal)) { score += 220.0; reason = "tier2_chara_3"; }
                            else if (relSlash.Contains("/chara_4/") || stem.StartsWith("chara_4_", StringComparison.Ordinal)) { score += 190.0; reason = "tier2_chara_4"; }
                            else if (relSlash.Contains("/chara_0/") || stem.StartsWith("chara_0_", StringComparison.Ordinal)) { score += 130.0; reason = "tier2_chara_0"; }
                            else if (relSlash.Contains("/chara_6/") || stem.StartsWith("chara_6_", StringComparison.Ordinal)) { score += 90.0; reason = "tier2_chara_6"; }
                            else if (relSlash.Contains("/chara_2/") || stem.StartsWith("chara_2_", StringComparison.Ordinal)) { score += 60.0; reason = "tier2_chara_2"; }
                            if (!string.IsNullOrEmpty(hintName) && stem.Contains(hintName.ToLowerInvariant())) score += 180.0;
                            if (!string.IsNullOrEmpty(hintSlot) && stem.EndsWith("_" + hintSlot.ToLowerInvariant(), StringComparison.Ordinal)) score += 120.0;
                        }
                        if (hasDims) score += Math.Log((double)w * h, 2.0) * 6.0;
                    }
                    else if (arch == ModThumbArchetypeV181.Font)
                    {
                        // Font mods only accept Tier 1 explicit preview artwork; reject raw UI/font textures.
                        return;
                    }
                    else
                    {
                        // AudioOrOther with a UI replacement image
                        if (isStageUi || isArenaUi || isTitleMenuUi || isCharaUi) score += 120.0;
                        if (hasDims) score += Math.Log((double)w * h, 2.0) * 10.0;
                    }
                }
                else if (forcedTier == 3)
                {
                    // Stage model diffuse fallback ONLY for Stage mods
                    if (archetype != ModThumbArchetypeV181.Stage) return;
                    if (hasDims)
                    {
                        if (Math.Min(w, h) < 128) return;
                        double aspect = Math.Max(w, h) / (double)Math.Min(w, h);
                        if (aspect > 4.0) return;
                    }
                    bool hasHeroCue = false;
                    double cueBonus = 0.0;
                    for (int ci = 0; ci < StageHeroCues.Length; ci++)
                    {
                        string cue = StageHeroCues[ci];
                        if (stem.Contains(cue) || relSlash.Contains("/" + cue.TrimStart('_') + "/"))
                        {
                            hasHeroCue = true;
                            cueBonus += (cue == "_col" || cue == "_dif" || cue == "_albedo" || cue == "_base") ? 90.0 : 55.0;
                        }
                    }
                    if (!hasHeroCue) return;

                    double penalty = 0.0;
                    for (int pi = 0; pi < StagePropPenalties.Length; pi++)
                    {
                        if (ContainsWord(stem, StagePropPenalties[pi])) penalty += 140.0;
                    }
                    score = 200.0 + Math.Min(cueBonus, 180.0) - penalty;
                    if (hasDims) score += Math.Log((double)w * h, 2.0) * 6.0;
                    reason = "tier3_stage_diffuse";
                }

                if (double.IsNegativeInfinity(score)) return;
                results.Add(new ThumbCandidateV181
                {
                    Path = filePath,
                    RelativePath = rel,
                    Tier = forcedTier,
                    Width = w,
                    Height = h,
                    Score = score,
                    Reason = reason
                });
            };

            // ---- Tier 1: info.toml preview, root raster images, preview subfolders ----
            try
            {
                string infoPath = Path.Combine(modDir, "info.toml");
                if (File.Exists(infoPath))
                {
                    Match m = Regex.Match(File.ReadAllText(infoPath), @"(?m)^\s*preview\s*=\s*[\u0022\u0027]([^\u0022\u0027]+)[\u0022\u0027]");
                    if (m.Success)
                    {
                        string p = Path.Combine(modDir, m.Groups[1].Value.Replace('/', '\\'));
                        if (File.Exists(p) && IsRasterImageExt(p))
                        {
                            addCandidate(p, 1);
                            if (results.Count > 0) results[results.Count - 1].Score += 200.0;
                        }
                    }
                }
            }
            catch { }

            try
            {
                string[] rootFiles = Directory.GetFiles(modDir);
                Array.Sort(rootFiles, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < rootFiles.Length; i++)
                {
                    if (IsRasterImageExt(rootFiles[i])) addCandidate(rootFiles[i], 1);
                }
            }
            catch { }

            for (int si = 0; si < PreviewSubdirs.Length; si++)
            {
                string sub = Path.Combine(modDir, PreviewSubdirs[si]);
                if (!Directory.Exists(sub)) continue;
                try
                {
                    string[] files = Directory.GetFiles(sub);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < files.Length && i < 24; i++)
                    {
                        if (IsRasterImageExt(files[i])) addCandidate(files[i], 1);
                    }
                }
                catch { }
            }

            // ---- Tier 2 & Tier 3 across all packaging roots ----
            var modRoots = ExpandedThumbDiscoveryV17136.EnumerateModRoots(modDir);
            for (int ri = 0; ri < modRoots.Count; ri++)
            {
                string root = modRoots[ri];
                string[] uiSubDirs = {
                    Path.Combine(root, "ui", "replace"),
                    Path.Combine(root, "ui", "replace_patch"),
                    Path.Combine(root, "ui", "layout")
                };
                for (int ui = 0; ui < uiSubDirs.Length; ui++)
                {
                    if (!Directory.Exists(uiSubDirs[ui])) continue;
                    try
                    {
                        int scanned = 0;
                        foreach (string f in Directory.EnumerateFiles(uiSubDirs[ui], "*.*", SearchOption.AllDirectories))
                        {
                            if (++scanned > 400) break;
                            if (IsCandidateExt(f)) addCandidate(f, 2);
                        }
                    }
                    catch { }
                }

                if (arch == ModThumbArchetypeV181.Stage)
                {
                    string stageRoot = Path.Combine(root, "stage");
                    if (Directory.Exists(stageRoot))
                    {
                        try
                        {
                            int scanned = 0;
                            foreach (string f in Directory.EnumerateFiles(stageRoot, "*.*", SearchOption.AllDirectories))
                            {
                                if (++scanned > 300) break;
                                if (IsCandidateExt(f)) addCandidate(f, 3);
                            }
                        }
                        catch { }
                    }
                }
            }

            results.Sort((a, b) =>
            {
                int c = b.Score.CompareTo(a.Score);
                if (c != 0) return c;
                return StringComparer.OrdinalIgnoreCase.Compare(a.RelativePath, b.RelativePath);
            });
            return results;
        }

        // Resolves the highest-scoring decodable thumbnail above MinQualityScoreV181 (or "" for clean placeholder).
        public static string ResolveBestThumb(
            string modDir, string modName, bool preferStage, string hintName, string hintSlot,
            Func<string, bool> canDecodeRaster)
        {
            try
            {
                ModThumbArchetypeV181 arch;
                var ranked = CollectAndScoreCandidates(modDir, modName, preferStage, hintName, hintSlot, out arch);
                int tried = 0;
                for (int i = 0; i < ranked.Count && tried < 10; i++)
                {
                    ThumbCandidateV181 c = ranked[i];
                    if (c.Score < MinQualityScoreV181) break;
                    tried++;
                    if (ExpandedThumbDiscoveryV17136.IsTextureExt(c.Path))
                    {
                        string png = ExpandedThumbDiscoveryV17136.DecodeAnyTextureToCachedPng(c.Path, c.Tier == 3 ? 512 : 256);
                        if (png.Length > 0) return png;
                    }
                    else if (IsRasterImageExt(c.Path))
                    {
                        if (canDecodeRaster == null || canDecodeRaster(c.Path)) return c.Path;
                    }
                }
            }
            catch { }
            return "";
        }
    }
}
