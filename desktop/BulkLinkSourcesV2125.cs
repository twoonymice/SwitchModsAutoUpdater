// v2.1.25 (Eric): one shared "Link Sources" bulk dialog for ALL mods or a single category (scope parameter).
// Quick Match + Deep Scan, shared remembered confidence slider, review list (thumbnail, title, author,
// confidence %, match type, checkbox), filter / sort / summary, Open on GameBanana, progress with Cancel,
// Apply and Undo last bulk link. Links are written to PC-local metadata only; nothing is written to the Switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class BulkLinkItemV2125
    {
        public ComponentRow Row;
        public BulkLinkCandidateV1420 Save;
        public string ModName = "";
        public string Category = "";
        public string Title = "";
        public string Author = "";
        public string Url = "";
        public int Confidence = 0;
        public string MatchType = "";     // "Quick Match" | "Deep Scan" | ""
        public bool IsGameBanana;
        public bool Checked;
        public bool UserToggled = false;
        public string Note = "";
        public GbSearchCandidate Gb;
        public string Hints = "";
        public bool WasShown, Expanded, Busy, Pinned;
        public int MoreShown = 5, QuickPage = 1, DeepPage = 1;
        public List<BulkCandV2200> Candidates = new List<BulkCandV2200>();
        public bool HasMatch { get { return Save != null && !string.IsNullOrEmpty(Save.LinkTarget); } }
        public WifiLimitInfoV2212 WifiLimitV2212;   // v2.2.12
        public bool WifiLimitKnownV2212;
        // v2.2.10: Deep Scan state shown on the panel: "", queued, running, done, cancelled, failed.
        public string DeepStateV2210 = "";
        public int ProgDoneV2210, ProgTotalV2210;
        public string ProgStageV2210 = "";
        public ScanEtaV2217 EtaV2217;   // v2.2.17 per-mod Deep Scan / Full check ETA
        public TextBlock OrderLabelV2210;
        public bool DeepDoneV2210 { get { return DeepStateV2210 == "done" || (DeepStateV2210.Length == 0 && MatchType == "Deep Scan"); } }
        public bool QuickOnlyV2210 { get { return !DeepDoneV2210 && (MatchType ?? "").StartsWith("Quick"); } }
    }

    public static partial class BulkLinkEngineV2125
    {
        public const int DefaultThreshold = 85;
        public const int MinThreshold = 0;   // v2.2.10: slider goes down to 0%
        public const int MaxThreshold = 100;

        // Test hook: replaces the whole per-mod lookup (Quick Match + Deep Scan).
        public static Func<ComponentRow, BulkLinkItemV2125> LookupHookForTest = null;
        static readonly SemaphoreSlim Gate = new SemaphoreSlim(2, 2);   // about 2 GameBanana requests at a time

        public static int Threshold
        {
            get
            {
                int v = (int)Math.Round(UiPrefsV166.BulkLinkThresholdV2125);
                if (v < MinThreshold || v > MaxThreshold) v = DefaultThreshold;
                return v;
            }
            set { UiPrefsV166.BulkLinkThresholdV2125 = Math.Max(MinThreshold, Math.Min(MaxThreshold, value)); }
        }

        public static string Norm(string s)
        {
            s = (s ?? "").ToLowerInvariant();
            s = Regex.Replace(s, @"\[[^\]]*\]|\([^)]*\)", " ");
            s = Regex.Replace(s, @"\b(v|ver|version)?\s*\d+(\.\d+)+\b|\bv\d+\b", " ");
            s = Regex.Replace(s, @"[^a-z0-9]+", " ");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        static double WordOverlap(string a, string b)
        {
            var wa = Norm(a).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 2).Distinct().ToList();
            var wb = new HashSet<string>(Norm(b).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (wa.Count == 0) return 0;
            return (double)wa.Count(w => wb.Contains(w)) / wa.Count;
        }

        // Confidence 0..100 from title agreement, version-tag stripping, author agreement and the search score.
        public static int ScoreGameBanana(ComponentRow row, GbSearchCandidate c, int searchScore, string detectedAuthors)
        {
            if (c == null) return 0;
            string local = row != null ? (string.IsNullOrEmpty(row.Component) ? row.ModFolder : row.Component) : "";
            string folder = row != null ? (row.ModFolder ?? "") : "";
            string ln = Norm(local), fn = Norm(folder), cn = Norm(c.Name);
            int score;
            if (cn.Length > 0 && (cn == ln || (fn.Length > 0 && cn == fn))) score = 90;
            else
            {
                double ov = Math.Max(WordOverlap(local, c.Name), folder.Length > 0 ? WordOverlap(folder, c.Name) : 0);
                double rev = WordOverlap(c.Name, local + " " + folder);
                score = (int)Math.Round(35 + 45 * Math.Min(ov, 0.5 + 0.5 * rev));
                if (ov >= 0.999 && rev < 0.999) score = Math.Min(score, 80);   // candidate adds extra words
            }
            score = Math.Max(score, Math.Min(searchScore, 88));
            string authors = ((row != null ? row.ModAuthors : "") ?? "") + " " + (detectedAuthors ?? "");
            if (!string.IsNullOrEmpty(c.Author) && authors.Trim().Length > 0 && authors.IndexOf(c.Author, StringComparison.OrdinalIgnoreCase) >= 0) score += 8;
            else if (c.AuthorMatch) score += 6;
            if (c.ExactTitle && score < 90) score = Math.Max(score, 88);
            return Math.Max(0, Math.Min(100, score));
        }

        static T WithGate<T>(Func<T> f, CancellationToken ct)
        {
            Gate.Wait(ct);
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    try { return f(); }
                    catch (System.Net.WebException wex)
                    {
                        var resp = wex.Response as System.Net.HttpWebResponse;
                        RateLimitRetryV2221.NoteException(wex);   // v2.2.21
                        if (resp != null && ((int)resp.StatusCode == 429 || (int)resp.StatusCode == 503) && attempt < 3)
                        {
                            RateLimitRetryV2221.BackoffSleep(1000 * (attempt + 1) * (attempt + 1));   // honor 429 with backoff
                            continue;
                        }
                        throw;
                    }
                }
            }
            finally { Gate.Release(); }
        }

        public static BulkLinkItemV2125 Lookup(ComponentRow row, CancellationToken ct)
        {
            if (LookupHookForTest != null) { var h = LookupHookForTest(row) ?? new BulkLinkItemV2125(); h.Row = row; FillNames(h, row); return h; }
            return CategoryBulkLinkV1420.UsesGameBanana(row) ? LookupGameBanana(row, ct) : LookupGitHub(row, ct);
        }

        internal static void FillNames(BulkLinkItemV2125 it, ComponentRow row)
        {
            if (row == null) return;
            if (it.ModName.Length == 0) it.ModName = DisabledModsV2223.TagName(row.Component ?? "", row);   // v2.2.23
            if (it.Category.Length == 0) it.Category = row.Section ?? "";
        }

        static BulkLinkItemV2125 LookupGameBanana(ComponentRow row, CancellationToken ct)
        {
            var it = new BulkLinkItemV2125 { Row = row, IsGameBanana = true };
            FillNames(it, row);
            string folder = GbLinkHelper.FolderOf(row);
            GbSearchCandidate best = null; int bestScore = -1; string bestType = "";
            try
            {
                var q = WithGate(() => GameBananaDiscovery.FindCandidates(folder, row.Component, row.ModAuthors ?? "", true), ct);
                foreach (var c in (q != null ? q.Candidates : null) ?? new List<GbSearchCandidate>())
                {
                    if (c == null || string.IsNullOrEmpty(c.ModId)) continue;
                    if ((c.ProfileUrl ?? "").IndexOf("/members/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    int s = ScoreGameBanana(row, c, (int)Math.Round(Math.Max(0, Math.Min(1, c.Score)) * 100), "");
                    if (s > bestScore) { bestScore = s; best = c; bestType = "Quick Match"; }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { it.Note = "Quick Match failed: " + ex.Message; }
            if (ct.IsCancellationRequested) throw new OperationCanceledException();

            // Deep Scan when Quick Match is not already a very strong match.
            if (bestScore < 95)
            {
                try
                {
                    var d = WithGate(() => DeepScanEngineV1423.ScanGameBananaMod(row, null, ct, null), ct);
                    foreach (var dc in (d != null ? d.Candidates : null) ?? new List<DeepScanGbCandidate>())
                    {
                        var c = dc != null ? dc.Candidate : null;
                        if (c == null || string.IsNullOrEmpty(c.ModId)) continue;
                        string u = c.ProfileUrl ?? "";
                        if (u.Length > 0 && u.IndexOf("/mods/", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        int s = ScoreGameBanana(row, c, (int)Math.Round(dc.DeepScore), d.DetectedAuthors);
                        if (d.DirectGbId.Length > 0 && d.DirectGbId == c.ModId) s = 100;
                        if (s > bestScore) { bestScore = s; best = c; bestType = "Deep Scan"; }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { if (it.Note.Length == 0) it.Note = "Deep Scan failed: " + ex.Message; }
            }
            if (best == null) { if (it.Note.Length == 0) it.Note = "No GameBanana match"; return it; }
            it.Gb = best;
            it.Title = best.Name ?? "";
            it.Author = best.Author ?? "";
            it.Url = !string.IsNullOrEmpty(best.ProfileUrl) ? best.ProfileUrl : "https://gamebanana.com/mods/" + best.ModId;
            it.Confidence = Math.Max(0, bestScore);
            it.MatchType = bestType;
            it.Save = new BulkLinkCandidateV1420 { Row = row, IsGameBanana = true, Gb = best, CandidateName = best.Name, LinkTarget = best.ModId, Url = it.Url, Confidence = it.Confidence };
            return it;
        }

        static BulkLinkItemV2125 LookupGitHub(ComponentRow row, CancellationToken ct)
        {
            var it = new BulkLinkItemV2125 { Row = row, IsGameBanana = false };
            FillNames(it, row);
            BulkLinkCandidateV1420 q = null;
            try { q = WithGate(() => CategoryBulkLinkV1420.Lookup(row, true), ct); } catch (OperationCanceledException) { throw; } catch { }
            if (ct.IsCancellationRequested) throw new OperationCanceledException();
            int bestScore = q != null && !string.IsNullOrEmpty(q.LinkTarget) ? q.Confidence : -1;
            string type = "Quick Match";
            BulkLinkCandidateV1420 best = bestScore >= 0 ? q : null;
            string author = best != null && best.LinkTarget.Contains("/") ? best.LinkTarget.Split('/')[0] : "";
            if (bestScore < 95)
            {
                try
                {
                    var d = WithGate(() => DeepScanEngineV1423.ScanGitHubMod(row, null, ct, null), ct);
                    foreach (var dc in (d != null ? d.Candidates : null) ?? new List<DeepScanGhCandidate>())
                    {
                        if (dc == null || dc.Repo == null || string.IsNullOrEmpty(dc.Repo.FullName)) continue;
                        if (dc.Confidence > bestScore)
                        {
                            bestScore = dc.Confidence; type = "Deep Scan";
                            best = new BulkLinkCandidateV1420 { Row = row, IsGameBanana = false, CandidateName = dc.Repo.FullName, LinkTarget = dc.Repo.FullName, Url = "https://github.com/" + dc.Repo.FullName, Confidence = dc.Confidence };
                            author = dc.Repo.FullName.Split('/')[0];
                        }
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }
            if (best == null) { it.Note = q != null && q.Note.Length > 0 ? q.Note : "No GitHub source found"; return it; }
            best.Row = row;
            it.Save = best;
            it.Title = best.CandidateName;
            it.Author = author;
            it.Url = best.Url;
            it.Confidence = Math.Max(0, Math.Min(100, bestScore));
            it.MatchType = type;
            return it;
        }

        // Unlinked mods only, optionally limited to one category (section). Already user-linked mods are skipped.
        public static List<ComponentRow> Scope(IEnumerable<ComponentRow> all, string category)
        {
            return (all ?? new List<ComponentRow>()).Where(r => r != null && CategoryBulkLinkV1420.IsUnlinked(r)
                && (DisabledModsV2223.IncludeInLinking || !DisabledModsV2223.IsDisabledRow(r))
                && (category == null || string.Equals(r.Section ?? "", category, StringComparison.Ordinal))).Distinct().ToList();
        }

        public static void ApplyThreshold(IEnumerable<BulkLinkItemV2125> items, int threshold, bool resetManual)
        {
            foreach (var it in items)
            {
                if (resetManual) it.UserToggled = false;
                if (!it.UserToggled) it.Checked = it.HasMatch && it.Confidence >= threshold;
                if (!it.HasMatch) it.Checked = false;
            }
        }

        public static string Summary(IEnumerable<BulkLinkItemV2125> items, int threshold)
        {
            var l = items.ToList();
            int above = l.Count(i => i.HasMatch && i.Confidence >= threshold);
            int below = l.Count(i => i.HasMatch && i.Confidence < threshold);
            int none = l.Count(i => !i.HasMatch);
            int sel = l.Count(i => i.Checked);
            return above + " matched · " + below + " below threshold · " + none + " no match · " + sel + " selected";
        }

        // ---- Undo last bulk link: snapshot of the PC-local link files taken right before Apply ----
        static readonly string[] LinkFiles = { "gamebanana_mods.json", "custom_sources.json", "sources_catalog.json" };
        static string UndoDir { get { return Path.Combine(Program.BaseDir ?? ".", "bulk_link_undo_v2125"); } }
        static string FilePath(string f) { return f == "custom_sources.json" ? SourceLinks.CustomPath : f == "gamebanana_mods.json" ? GameBananaClient.MappingPath : Path.Combine(Program.BaseDir ?? ".", f); }

        public static bool CanUndo { get { return File.Exists(Path.Combine(UndoDir, "undo.txt")); } }

        public static void SnapshotForUndo()
        {
            string dir = UndoDir;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var missing = new List<string>();
            foreach (var f in LinkFiles)
            {
                string src = FilePath(f);
                if (File.Exists(src)) File.Copy(src, Path.Combine(dir, f), true); else missing.Add(f);
            }
            File.WriteAllText(Path.Combine(dir, "undo.txt"), string.Join("\n", missing.ToArray()), new System.Text.UTF8Encoding(false));
        }

        public static bool UndoLast()
        {
            string dir = UndoDir;
            string marker = Path.Combine(dir, "undo.txt");
            if (!File.Exists(marker)) return false;
            var missing = new HashSet<string>(File.ReadAllText(marker).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0));
            foreach (var f in LinkFiles)
            {
                string dst = FilePath(f);
                string bak = Path.Combine(dir, f);
                if (missing.Contains(f)) { if (File.Exists(dst)) File.Delete(dst); }
                else if (File.Exists(bak)) File.Copy(bak, dst, true);
            }
            try { Directory.Delete(dir, true); } catch { }
            try { GameBananaDiscovery.ClearCaches(); } catch { }
            return true;
        }
    }

    public partial class MainWindow
    {
        Button linkAllBtnV2125;

        public List<ComponentRow> AllRowsForBulkLinkV2125()
        {
            var l = new List<ComponentRow>();
            l.AddRange(allRows); l.AddRange(switchRows); l.AddRange(smashRows);
            return l.Where(r => r != null).Distinct().ToList();
        }

        public void RefreshAllRowsAfterBulkUndoV2125()
        {
            try
            {
                SourceLinkSnapshotV189.Invalidate();
                var map = GameBananaClient.LoadMappings();
                var custom = SourceLinks.LoadCustom();
                var changed = new List<ComponentRow>();
                foreach (var r in AllRowsForBulkLinkV2125())
                {
                    if (r.IsCosmeticMod)
                    {
                        GbModMapping m;
                        bool has = map.TryGetValue(GbLinkHelper.FolderOf(r), out m) && m != null;
                        string id = has ? m.ModId ?? "" : "";
                        if (id == (r.GameBananaId ?? "")) continue;
                        r.GameBananaId = id; r.GameBananaUrl = has ? m.Url : "";
                        changed.Add(r);
                    }
                    else
                    {
                        CustomSource cs;
                        bool has = custom.TryGetValue(SourceLinks.RowKey(r), out cs) && cs != null;
                        if (has != r.SourceOverridden || (has && !string.Equals(cs.Repo ?? "", r.Repo ?? "", StringComparison.OrdinalIgnoreCase))) changed.Add(r);
                    }
                }
                RefreshBulkRowsV2200(changed, "bulk-link-undo");
            }
            catch { }
        }

        public BulkLinkSourcesDialogV2125 OpenBulkLinkSourcesV2125(string category, bool show)
        {
            var rows = BulkLinkEngineV2125.Scope(BulkRowsV2200(category, null), null);
            var dlg = new BulkLinkSourcesDialogV2125(this, category, rows);
            if (show) ShowModelessV1736(dlg);   // v2.2.0: modeless so Details actions can open their own windows
            return dlg;
        }

        public void InstallBulkLinkAllButtonV2125()
        {
            if (linkAllBtnV2125 != null) return;
            var shell = UtilitiesExpandedForTestV214 as DockPanel;
            if (shell == null) return;
            var bar = shell.Children.OfType<WrapPanel>().FirstOrDefault();
            if (bar == null) return;
            linkAllBtnV2125 = new Button
            {
                Content = "Link Sources for All Mods…", Tag = "LinkSourcesAllV2125", Height = 24,
                Margin = new Thickness(6, 2, 0, 2), Padding = new Thickness(10, 0, 10, 0), Cursor = Cursors.Hand,
                ToolTip = "Quick Match + Deep Scan for every unlinked mod in all categories, with a confidence threshold and a review list before linking. Works in Hardware Mode and Emulator Mode."
            };
            linkAllBtnV2125.Click += (s, e) => OpenBulkScopePickerV2200(true);
            bar.Children.Add(linkAllBtnV2125);
        }
        public Button LinkAllButtonForTestV2125 { get { return linkAllBtnV2125; } }
    }

}
