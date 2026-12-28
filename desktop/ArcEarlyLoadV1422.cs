// v1.4.22: the ARCropolis profile/workspace dropdown on Smash Mods loads early.
//  - The last-discovered profile/workspace choices (Key + Label) are cached in ui_prefs.json ("arc_profile_choices").
//  - On startup and whenever the Smash Mods page is shown, the dropdown is hydrated from that cache immediately
//    (before any scan starts) when more than one profile/workspace was previously seen.
//  - A lightweight background read of /ultimate/arcropolis/config/ runs first (before crawling /ultimate/mods/)
//    when connecting / switching to Smash Mods / starting a scan or conflict scan, and updates the dropdown + cache.
//    ConflictDetector reuses that freshly read choice list once (no duplicate reads).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public static class ArcProfileChoicesCacheV1422
    {
        public static string Path_ { get { return EmulatorModeV200.StatePath("arc_prefs.json", Path.Combine(Program.BaseDir ?? ".", "ui_prefs.json")); } }

        static string Esc(string s) { return ArcProfilePrefsV1420.EscapeForJsonV1420(s); }
        static string Unesc(string s) { return (s ?? "").Replace("\\\"", "\"").Replace("\\\\", "\\"); }

        public static void Save(List<ArcWorkspaceChoice> choices)
        {
            try
            {
                var sb = new StringBuilder("[");
                bool first = true;
                foreach (var c in choices ?? new List<ArcWorkspaceChoice>())
                {
                    if (c == null) continue;
                    if (!first) sb.Append(","); first = false;
                    sb.Append("{\"k\":\"").Append(Esc(c.Key)).Append("\",\"l\":\"").Append(Esc(c.Label)).Append("\"}");
                }
                sb.Append("]");
                string json = File.Exists(Path_) ? File.ReadAllText(Path_) : "";
                string pair = "\"arc_profile_choices\": " + sb;
                var rx = new Regex("\"arc_profile_choices\"\\s*:\\s*\\[(?:[^\\]\"\\\\]|\"(?:[^\"\\\\]|\\\\.)*\")*\\]");
                if (rx.IsMatch(json)) json = rx.Replace(json, pair.Replace("$", "$$"));
                else
                {
                    int close = json.LastIndexOf('}');
                    if (close < 0) json = "{\r\n  " + pair + "\r\n}\r\n";
                    else
                    {
                        string before = json.Substring(0, close).TrimEnd();
                        bool empty = before.EndsWith("{");
                        json = before + (empty ? "" : ",") + "\r\n  " + pair + "\r\n}\r\n";
                    }
                }
                File.WriteAllText(Path_, json, new UTF8Encoding(false));
            }
            catch { }
        }

        public static List<ArcWorkspaceChoice> Load()
        {
            var res = new List<ArcWorkspaceChoice>();
            try
            {
                if (!File.Exists(Path_)) return res;
                string json = File.ReadAllText(Path_);
                var arr = Regex.Match(json, "\"arc_profile_choices\"\\s*:\\s*\\[(.*?)\\]\\s*(?:,|\\})", RegexOptions.Singleline);
                if (!arr.Success) return res;
                foreach (Match m in Regex.Matches(arr.Groups[1].Value, "\\{\\s*\"k\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*,\\s*\"l\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*\\}"))
                {
                    string key = Unesc(m.Groups[1].Value), label = Unesc(m.Groups[2].Value);
                    int bar = key.LastIndexOf('|');
                    if (bar <= 0) continue;
                    string dir = key.Substring(0, bar), ws = key.Substring(bar + 1);
                    string uid = dir.Substring(dir.LastIndexOf('/') + 1);
                    var c = new ArcWorkspaceChoice
                    {
                        Dir = dir, Workspace = ws, CachedLabelV1422 = label, FromCacheV1422 = true,
                        UidTail = uid.Length > 4 ? uid.Substring(uid.Length - 4) : uid,
                        IsActiveWorkspace = label.EndsWith("(active)", StringComparison.Ordinal)
                    };
                    var rk = Regex.Match(label, "^Profile (\\d+)");
                    int rank; c.ProfileRank = rk.Success && int.TryParse(rk.Groups[1].Value, out rank) ? rank : 99;
                    res.Add(c);
                }
            }
            catch { }
            UserNamesV202.ApplyV202(res);   // v2.0.2: "User N" by UID folder order (nicknames arrive with the live read)
            foreach (var c in res) c.CachedLabelV1422 = c.Label;   // v2.0.2: never show old cached "Profile N (…tail)" labels
            return res;
        }
    }

    public partial class MainWindow
    {
        bool arcCacheHydratedV1422 = false;
        int arcEarlyFetchGenV1422 = 0;
        public int ArcEarlyFetchCountForTest = 0;
        public bool ArcEarlyFetchDoneForTest = false;
        public bool ArcDropdownFromCacheForTest = false;
        public static Func<ISwitchFs> ArcEarlySourceHookForTest = null;   // tests: fake SD instead of the real Switch

        // Startup: hydrate from cache right away (before the launch check), then read the Switch config early.
        public void InitArcProfileEarlyV1422()
        {
            HydrateArcProfilesFromCacheV1422();
            if ((!isTestMode && !Program.SelfTestRunV1422) || ArcEarlySourceHookForTest != null) StartEarlyArcProfileFetchV1422("startup");
        }

        public void HydrateArcProfilesFromCacheV1422()
        {
            if (arcProfileBoxV1420 == null) return;
            if (!arcPrefLoadedV1420)
            {
                arcPrefLoadedV1420 = true;
                string saved = ArcProfilePrefsV1420.Load();
                ArcPresetReader.SelectedChoiceKey = string.IsNullOrEmpty(saved) ? null : saved;
            }
            if (!arcCacheHydratedV1422 && (ArcPresetReader.LastChoices == null || ArcPresetReader.LastChoices.Count == 0))
            {
                arcCacheHydratedV1422 = true;
                var cached = ArcProfileChoicesCacheV1422.Load();
                if (cached.Count > 0)
                {
                    ArcPresetReader.LastChoices = cached;
                    var pick = ArcPresetReader.PickChoice(cached, ArcPresetReader.SelectedChoiceKey);
                    ArcPresetReader.LastSelectedKey = pick != null ? pick.Key : "";
                    ArcDropdownFromCacheForTest = true;
                }
            }
            UpdateArcProfilePickerVisibilityV1420();
            InitArcPresetStateV1426();   // v1.4.26: cached preset -> instant toggles, otherwise Loading…
        }

        // Lightweight, non-blocking read of /ultimate/arcropolis/config/ only.
        public void StartEarlyArcProfileFetchV1422(string reason)
        {
            int gen = ++arcEarlyFetchGenV1422;
            ArcEarlyFetchDoneForTest = false;
            string mode = scanModeOverride;
            Task.Run(() =>
            {
                try
                {
                    ISwitchFs fs = null;
                    if (ArcEarlySourceHookForTest != null) fs = ArcEarlySourceHookForTest();
                    else if (ToggleSourceHookForTest != null) fs = ToggleSourceHookForTest();
                    else { var l = new List<string>(); string kind; fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); }
                    if (fs == null) { Dispatcher.BeginInvoke(new Action(() => { if (gen == arcEarlyFetchGenV1422) OnLiveArcChoicesV1426(null); })); ArcEarlyFetchDoneForTest = true; return; }   // v1.4.26
                    var choices = ArcPresetReader.ListChoices(fs);
                    ArcPresetReader.RememberChoicesV1422(fs, choices);
                    if (choices.Count > 0) ArcProfileChoicesCacheV1422.Save(choices);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (gen != arcEarlyFetchGenV1422) return;
                        ArcEarlyFetchCountForTest++;
                        ArcDropdownFromCacheForTest = false;
                        UpdateArcProfilePickerVisibilityV1420();
                        OnLiveArcChoicesV1426(choices);   // v1.4.26: reconcile Toggle/Conflicts in place as soon as the preset is read
                        ArcEarlyFetchDoneForTest = true;
                    }));
                }
                catch { ArcEarlyFetchDoneForTest = true; }
            });
        }
    }
}
