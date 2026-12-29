// v1.4.26: category header "Disable All" / "Enable All" (aligned under the Toggle column).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public int CategoryToggleAllRunsForTestV1426 = 0;
        public ArcPresetToggleV1422.BatchResultV1426 LastCategoryBatchForTestV1426 = null;
        public bool CategoryToggleAllDoneForTestV1426 = true;
        public int CategoryNonArcTogglesForTestV1426 = 0;

        public List<ComponentRow> CategoryRowsForTestV1426(string section)
        {
            var res = new List<ComponentRow>();
            foreach (var gi in FindChildrenV1420<GroupItem>(grid))
                if (GroupNameOfV1420(gi) == section) return GroupRowsV1420(gi.DataContext as CollectionViewGroup);
            return allRows.Where(r => r.Section == section).ToList();
        }

        void OnCategoryToggleAllClickV1426(object sender, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button;
            if (b == null) return;
            bool isEnable = Equals(b.Tag, "CategoryEnableAllV1426"), isDisable = Equals(b.Tag, "CategoryDisableAllV1426");
            if (!isEnable && !isDisable) return;
            e.Handled = true;
            if (!b.IsEnabled) return;
            var gi = FindParentV1420<GroupItem>(b);
            string name = GroupNameOfV1420(gi);
            if (name == null) return;
            var rows = GroupRowsV1420(gi.DataContext as CollectionViewGroup).Where(r => r != null && r.ShowDisableToggle).ToList();
            if (rows.Count == 0 || rows.Any(r => ArcPresetStateV1426.ToggleBlocked(r))) return;
            RunCategoryToggleAllV1426(name, rows, isDisable);
        }

        public void RunCategoryToggleAllV1426(string category, List<ComponentRow> rows, bool disable)
        {
            if (EmulatorModeV200.On && !ConfirmEmulatorWriteV200("changing " + category)) return;   // v2.0.0
            CategoryToggleAllRunsForTestV1426++;
            CategoryToggleAllDoneForTestV1426 = false;
            var arcRows = rows.Where(r => ArcPresetToggleV1422.Handles(r)).ToList();
            var otherRows = rows.Where(r => !ArcPresetToggleV1422.Handles(r)).ToList();
            string mode = scanModeOverride;
            SetRowStatusMessage((disable ? "Disabling " : "Enabling ") + "all mods in " + category + "…");
            var t = new Thread(() =>
            {
                ArcPresetToggleV1422.BatchResultV1426 batch = null;
                var otherResults = new List<KeyValuePair<ComponentRow, DisableResult>>();
                var alsoDisabled = new List<string>();
                bool cancelled = false;
                try
                {
                    ISwitchFs fs = ToggleSourceHookForTest != null ? ToggleSourceHookForTest() : null;
                    if (fs == null) { var l = new List<string>(); string kind; fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); }
                    var target = fs != null ? PushEngine.Wrap(fs, null) : null;

                    var targets = arcRows.Where(r => DisableToggle.IsDisabledRow(r) != disable).ToList();
                    if (!disable && targets.Count > 0 && fs != null)
                    {
                        // v1.4.28: Conflict check before enabling: check each target against already-enabled mods
                        // AND pairwise among the disabled mods being enabled together.
                        var merged = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                        var targetFiles = new List<KeyValuePair<string, HashSet<string>>>();
                        var pairwiseSkip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        Action<string, IEnumerable<string>> addConflicts = (modKey, paths) =>
                        {
                            List<string> list;
                            if (!merged.TryGetValue(modKey, out list)) { list = new List<string>(); merged[modKey] = list; }
                            foreach (var p in paths)
                                if (!list.Contains(p, StringComparer.OrdinalIgnoreCase)) list.Add(p);
                        };
                        foreach (var r in targets)
                        {
                            string f = ModConflictDetector.ExtractModFolderName(r);
                            if (string.IsNullOrEmpty(f)) continue;
                            string clean = f.TrimStart('.');
                            try
                            {
                                var files = ModConflictDetector.ScanSingleMod(fs, "ultimate/mods/" + clean, CancellationToken.None);
                                targetFiles.Add(new KeyValuePair<string, HashSet<string>>(clean, files));
                                var cr = ModConflictDetector.CheckIncomingAgainstEnabled(clean, files, fs, false, null, CancellationToken.None);
                                if (cr != null && cr.HasConflicts)
                                    foreach (var kv in cr.ConflictsByMod) addConflicts(kv.Key, kv.Value);
                            }
                            catch { }
                        }
                        for (int i = 0; i < targetFiles.Count; i++)
                        {
                            for (int j = i + 1; j < targetFiles.Count; j++)
                            {
                                var overlap = targetFiles[i].Value.Where(p => targetFiles[j].Value.Contains(p)).ToList();
                                if (overlap.Count > 0)
                                {
                                    addConflicts(targetFiles[i].Key, overlap);
                                    addConflicts(targetFiles[j].Key, overlap);
                                    pairwiseSkip.Add(targetFiles[j].Key);
                                }
                            }
                        }
                        if (merged.Count > 0)
                        {
                            var ctx = new ConflictWarningContext { ModName = category + " (" + targets.Count + " mods)", ConflictsByMod = merged };
                            ConflictWarningDecision decision = ConflictWarningDecision.Cancel;
                            Dispatcher.Invoke(new Action(() => { decision = ConflictWarningDialog.Prompt(this, ctx); }));
                            if (decision == ConflictWarningDecision.Cancel) cancelled = true;
                            else if (decision == ConflictWarningDecision.DisableConflictingAndProceed)
                            {
                                var own = new HashSet<string>(targets.Select(r => (ModConflictDetector.ExtractModFolderName(r) ?? "").TrimStart('.')), StringComparer.OrdinalIgnoreCase);
                                foreach (var cf in merged.Keys.ToList())
                                {
                                    if (own.Contains(cf)) continue;
                                    var synth = new ComponentRow { Component = cf, ModFolder = cf, Category = "Cosmetic Mod", IsCosmeticMod = true, OnSwitch = "yes", SwitchPath = "ultimate/mods/" + cf };
                                    var dRes = ArcPresetToggleV1422.Handles(synth) ? ArcPresetToggleV1422.Run(synth, fs, target, null) : DisableToggle.Run(synth, target, null);
                                    if (dRes.Ok) { alsoDisabled.Add(cf); ModConflictDetector.Cache.RemoveMod(cf); }
                                }
                                if (pairwiseSkip.Count > 0)
                                    targets = targets.Where(r => !pairwiseSkip.Contains((ModConflictDetector.ExtractModFolderName(r) ?? "").TrimStart('.'))).ToList();
                            }
                        }
                    }
                    if (!cancelled && targets.Count > 0)
                        batch = ArcPresetToggleV1422.RunBatchV1426(targets, disable, fs, target);

                    foreach (var r in otherRows)
                    {
                        if (ArcPresetStateV1426.IsArcModsRowLoose(r)) continue;   // ARCropolis rows are only changed through the preset
                        if (DisableToggle.IsDisabledRow(r) != disable)
                        {
                            var res = DisableToggle.Run(r, target, null);
                            otherResults.Add(new KeyValuePair<ComponentRow, DisableResult>(r, res));
                        }
                    }
                }
                catch (Exception ex) { batch = new ArcPresetToggleV1422.BatchResultV1426 { Message = "Category toggle failed: " + ex.Message }; }

                var batchRef = batch;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    LastCategoryBatchForTestV1426 = batchRef;
                    if (cancelled) { AppendLog("Enable All for " + category + " cancelled due to mod conflicts. Nothing was changed."); SetRowStatusMessage("Enable All cancelled — nothing was changed."); }
                    if (batchRef != null)
                    {
                        AppendLog(batchRef.Message);
                        if (batchRef.Ok)
                        {
                            foreach (var r in arcRows)
                            {
                                if (disable) { r.ArcDisabledByPresetV1422 = true; r.IsDisabled = true; ArcPresetToggleV1422.MarkDisabledKeepInfoV1424(r); }
                                else { r.ArcDisabledByPresetV1422 = false; r.IsDisabled = false; r.Installed = "Installed"; }
                                r.RaiseToggleChanged();
                            }
                        }
                    }
                    foreach (var kv in otherResults)
                    {
                        var r = kv.Key; var res = kv.Value;
                        if (res == null || !res.Ok) { if (res != null) AppendLog(res.Message); continue; }
                        CategoryNonArcTogglesForTestV1426++;
                        if (!string.IsNullOrEmpty(res.NewPath)) r.SwitchPath = res.NewPath;
                        if (res.NowDisabled) { r.IsDisabled = true; DisableToggle.MarkDisabled(r); }
                        else { r.IsDisabled = false; if (r.Status == "Disabled") { r.Status = "Installed"; r.StatusKind = "ok"; } }
                        r.RaiseToggleChanged();
                    }
                    if (alsoDisabled.Count > 0)
                    {
                        var set = new HashSet<string>(alsoDisabled, StringComparer.OrdinalIgnoreCase);
                        foreach (var r2 in smashRows.Concat(allRows).Distinct())
                        {
                            string f2 = ModConflictDetector.ExtractModFolderName(r2);
                            if (set.Contains(f2) && !DisableToggle.IsDisabledRow(r2)) { r2.ArcDisabledByPresetV1422 = true; r2.IsDisabled = true; ArcPresetToggleV1422.MarkDisabledKeepInfoV1424(r2); r2.RaiseToggleChanged(); }
                        }
                    }
                    try
                    {
                        if (ModConflictDetector.Cache.HasData)
                        {
                            var updated = ModConflictDetector.ComputeFromIndex(ModConflictDetector.Cache.Snapshot());
                            ModConflictDetector.ApplyToRows(smashRows, updated);
                            if (activePage == AppPage.Smash) ModConflictDetector.ApplyToRows(allRows, updated);
                        }
                        else { ArcPresetToggleV1422.ApplyToRows(smashRows); }
                    }
                    catch { }
                    BuildFilterPills(); UpdateSummary();
                    QueueCategoryRefreshV1420();
                    if (galleryModeV1780) RefreshGalleryV1780();
                        PublishFromMainV2121("toggle");   // v2.1.21
                        CategoryToggleAllDoneForTestV1426 = true;
                }));
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
