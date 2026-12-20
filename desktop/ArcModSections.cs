// v1.4.14: classifies /ultimate/mods/ folders (ARCropolis mods) into Cosmetic Mods, Moveset & Gameplay, or Stages & Audio.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SwitchAutoUpdater
{
    public static class ArcModSections
    {
        public const string CosmeticCategory = "Cosmetic Mod";
        public const string MovesetCategory = "Moveset Mod";
        public const string StagesAudioCategory = "Stage / Audio Mod";

        public static bool IsArcCategory(string category)
        {
            string c = (category ?? "").Trim();
            return c == CosmeticCategory || c == MovesetCategory || c == StagesAudioCategory;
        }

        static readonly Regex MovesetWords = new Regex(@"moveset|gameplay|overhaul|balance|physics|character slot|combo|mechanic", RegexOptions.IgnoreCase);
        static readonly Regex StageAudioWords = new Regex(@"\bstage|music|\baudio|voice|sound|\bbgm\b|\bcsm\b|soundtrack", RegexOptions.IgnoreCase);
        static readonly Regex CosmeticWords = new Regex(@"skin|costume|model|texture|ui|portrait|effect|cosmetic", RegexOptions.IgnoreCase);

        // paths: relative paths inside the mod folder (lower-case not required), '/' separated.
        public static string Classify(IEnumerable<string> paths, ModInfoToml toml, string gbCategory)
        {
            var p = (paths ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)).Select(x => x.Replace('\\', '/').Trim('/').ToLowerInvariant()).ToList();
            bool movesetFiles = false, stageAudio = false, cosmeticFiles = false;
            foreach (var low in p)
            {
                string top = low.Split('/')[0];
                string file = low.Contains("/") ? low.Substring(low.LastIndexOf('/') + 1) : low;
                if (top == "param" || file == "vl.prc" || file.EndsWith("vl.prc") || low.Contains("fighter_param")
                    || top == "motion" || low.Contains("/motion/") || top == "script" || low.Contains("/script/")
                    || file.EndsWith(".nro") || file.EndsWith(".acmd"))
                    movesetFiles = true;
                if (top == "stage" || top == "sound" || top == "stream;" || file.EndsWith(".nus3audio") || file.EndsWith(".nus3bank") || file.Contains("bgm"))
                    stageAudio = true;
                if (top == "fighter" || top == "ui" || top == "effect") cosmeticFiles = true;
            }
            string text = toml == null ? "" : ((toml.Category ?? "") + " " + (toml.DisplayName ?? "") + " " + (toml.Description ?? ""));
            string gb = gbCategory ?? "";
            bool movesetText = MovesetWords.IsMatch(text) || MovesetWords.IsMatch(gb);
            bool stageText = StageAudioWords.IsMatch(text) || StageAudioWords.IsMatch(gb);
            bool cosmeticText = CosmeticWords.IsMatch(toml != null ? (toml.Category ?? "") : "") || CosmeticWords.IsMatch(gb);

            if (movesetFiles || movesetText) return MovesetCategory;
            if (stageAudio && !cosmeticFiles) return StagesAudioCategory;
            if (stageText && !cosmeticText && !cosmeticFiles) return StagesAudioCategory;
            if (stageAudio && stageText && !cosmeticText) return StagesAudioCategory;
            return CosmeticCategory;
        }

        // Shallow listing (mod folder + one level down) — enough to see fighter/, stage/, sound/, param/, *.nro.
        public static List<string> ListShallow(ISwitchFs fs, string relDir)
        {
            var outp = new List<string>();
            if (fs == null) return outp;
            List<FsEntry> top;
            try { top = fs.List(relDir); } catch { return outp; }
            foreach (var e in top)
            {
                if (e.Name == "." || e.Name == "..") continue;
                outp.Add(e.Name);
                if (e.IsDir)
                {
                    try { foreach (var c in fs.List(relDir + "/" + e.Name)) if (c.Name != "." && c.Name != "..") outp.Add(e.Name + "/" + c.Name); } catch { }
                }
            }
            return outp;
        }

        public static string ClassifyOnSwitch(ISwitchFs fs, string relDir, ModInfoToml toml)
        {
            try { return Classify(ListShallow(fs, relDir), toml, ""); } catch { return CosmeticCategory; }
        }
    }
}
