using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{

    // v1.4.26: honest Loading… toggles until the selected ARCropolis preset is known, instant cached profile switching,
    // and non-blocking background preset reads.
    public partial class MainWindow
    {
        int arcSwitchGenV1426 = 0;
        TextBlock arcPresetStatusV1426;
        public int ArcSwitchBlockingReadsForTestV1426 = 0;   // must stay 0: no Switch reads on the UI thread
        public int ArcAsyncLoadsForTestV1426 = 0;
        public bool ArcAsyncDoneForTestV1426 = true;
        public static Func<ISwitchFs> ArcSwitchSourceHookForTestV1426 = null;
        public static int ArcSwitchDelayMsForTestV1426 = 0;
        public TextBlock ArcPresetStatusForTestV1426 { get { return arcPresetStatusV1426; } }

        List<string> ArcFoldersV1426()
        {
            var set = new List<string>();
            foreach (var r in smashRows.Concat(allRows).Distinct())
            {
                if (!ArcPresetStateV1426.IsArcModsRowLoose(r)) continue;
                string f = ModConflictDetector.ExtractModFolderName(r);
                if (!string.IsNullOrEmpty(f) && !set.Contains(f)) set.Add(f);
            }
            return set;
        }

        string SelectedArcKeyV1426()
        {
            var choices = ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>();
            var pick = ArcPresetReader.PickChoice(choices, ArcPresetReader.SelectedChoiceKey);
            if (pick != null) return pick.Key;
            if (!string.IsNullOrEmpty(ArcPresetReader.LastSelectedKey)) return ArcPresetReader.LastSelectedKey;
            return ArcPresetReader.SelectedChoiceKey ?? "";
        }

        void RaiseArcRowsV1426()
        {
            foreach (var r in smashRows.Concat(allRows).Distinct()) if (r != null) r.RaiseArcToggleV1426();
            try { QueueCategoryRefreshV1420(); } catch { }
            // v2.1.12: Details view repaints from the IsDisabledState binding, but the main mod list
            // Gallery view paints each card once and reuses it, so an ARCropolis profile/workspace
            // switch left cards showing the previous profile's enabled highlight / disabled grey.
            // Re-run the gallery reconcile now that the active profile's enabled set is applied;
            // cards whose enabled state changed rebuild (thumbnails repaint from cache), others stay.
            try { if (galleryModeV1780) RefreshGalleryV1780(); } catch { }
        }

        void SetArcStatusV1426(string text)
        {
            if (arcPresetStatusV1426 == null) return;
            arcPresetStatusV1426.Text = text ?? "";
            arcPresetStatusV1426.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            SyncArcGroupPanelV189();
        }

        // Applies a known preset (cached or live) to Smash rows in place: Toggle + Conflicts.
        public void ApplyArcPresetChoiceV1426(ArcWorkspaceChoice choice, string sourceNote)
        {
            if (choice == null) return;
            var folders = ArcFoldersV1426();
            var st = ArcPresetStateV1426.StateForChoice(choice, folders);
            ModConflictDetector.Cache.ArcState = st;
            if (!st.HasPreset && !st.LegacyDiscovery) { ArcPresetStateV1426.Known = false; ArcPresetStateV1426.Unavailable = true; }
            else ArcPresetStateV1426.Known = true;
            if (ArcPresetStateV1426.Known) { ArcPresetStateV1426.Unavailable = false; ArcPresetStateV1426.LastKnownKey = choice.Key; }
            ArcPresetStateV1426.Pending = false;
            if (st.HasPreset) ArcPresetReader.LastSelectedKey = choice.Key;
            ReconcileArcRowsV1426();
            SetArcStatusV1426(null);
            QueueProfileSyncV190();   // v1.9.0
        }

        bool workspaceSyncHookedV2117 = false;
        internal void EnsureWorkspaceSyncHookV2117()
        {
            if (workspaceSyncHookedV2117) return;
            workspaceSyncHookedV2117 = true;
            Action<string> handler = root =>
            {
                try
                {
                    if (Dispatcher.HasShutdownStarted) return;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            ReconcileArcRowsV1426();
                            ApplyRowFilter();
                            UpdateSummary();
                        }
                        catch { }
                    }));
                }
                catch { }
            };
            WorkspaceStateV217.WorkspaceToggledV2117 += handler;
            Closed += (s, e) => { WorkspaceStateV217.WorkspaceToggledV2117 -= handler; };
        }

        // Synchronous helper for self-tests and direct UI-thread refreshes after an external manager toggle.
        public void SyncMainListFromWorkspaceV2117()
        {
            ReconcileArcRowsV1426();
            try { ApplyRowFilter(); UpdateSummary(); } catch { }
        }

        void ReconcileArcRowsV1426()
        {
            try
            {
                if (ModConflictDetector.Cache.HasData)
                {
                    var updated = ModConflictDetector.ComputeFromIndex(ModConflictDetector.Cache.Snapshot());
                    ModConflictDetector.ApplyToRows(smashRows, updated);
                    if (activePage == AppPage.Smash) ModConflictDetector.ApplyToRows(allRows, updated);
                }
                else
                {
                    ArcPresetToggleV1422.RestoreBeforeConflicts(smashRows);
                    ArcPresetToggleV1422.ApplyToRows(smashRows);
                    if (activePage == AppPage.Smash) { ArcPresetToggleV1422.RestoreBeforeConflicts(allRows); ArcPresetToggleV1422.ApplyToRows(allRows); }
                }
            }
            catch (Exception ex) { AppendLog("Could not apply ARCropolis preset state: " + ex.Message); }
            RaiseArcRowsV1426();
        }

        // Startup / page switch: use the local preset cache if the selected profile/workspace is cached, else Loading….
        public void InitArcPresetStateV1426()
        {
            EnsureWorkspaceSyncHookV2117();
            if (ArcPresetStateV1426.Known && !ArcPresetStateV1426.Pending) return;
            string key = SelectedArcKeyV1426();
            ArcWorkspaceChoice c;
            if (ArcPresetCacheV1426.TryGet(key, out c)) ApplyArcPresetChoiceV1426(c, "cache");
            else if (ArcPresetReader.LastChoices == null || ArcPresetReader.LastChoices.Count == 0)
            {
                // No ARCropolis profiles known yet: nothing to wait for (legacy folder toggles).
                ArcPresetStateV1426.Pending = false;
            }
            else
            {
                ArcPresetStateV1426.Known = false;
                ArcPresetStateV1426.Pending = true;
                ArcPresetStateV1426.PendingKey = key;
                SetArcStatusV1426("Loading ARCropolis preset…");
                RaiseArcRowsV1426();
            }
        }

        // Called on the UI thread when a live ARCropolis config read finished.
        public void OnLiveArcChoicesV1426(List<ArcWorkspaceChoice> choices)
        {
            if (choices == null || choices.Count == 0)
            {
                if (!ArcPresetStateV1426.Known) { ArcPresetStateV1426.Pending = false; ArcPresetStateV1426.Unavailable = true; SetArcStatusV1426(null); RaiseArcRowsV1426(); }
                return;
            }
            ArcPresetCacheV1426.StoreChoices(choices);
            var pick = ArcPresetReader.PickChoice(choices, ArcPresetReader.SelectedChoiceKey);
            if (pick == null) return;
            string want = ArcPresetStateV1426.Pending && !string.IsNullOrEmpty(ArcPresetStateV1426.PendingKey) ? ArcPresetStateV1426.PendingKey : pick.Key;
            var target = choices.FirstOrDefault(c => c.Key == want) ?? pick;
            ApplyArcPresetChoiceV1426(target, "live");
        }

        // Non-blocking background read of the ARCropolis presets; applies only if the selection is unchanged.
        void StartArcPresetBackgroundReadV1426(string key, bool showLoading)
        {
            int gen = ++arcSwitchGenV1426;
            ArcAsyncDoneForTestV1426 = false;
            string mode = scanModeOverride;
            if (showLoading) SetArcStatusV1426("Loading ARCropolis preset…");
            System.Threading.Tasks.Task.Run(() =>
            {
                List<ArcWorkspaceChoice> choices = null;
                try
                {
                    if (ArcSwitchDelayMsForTestV1426 > 0) System.Threading.Thread.Sleep(ArcSwitchDelayMsForTestV1426);
                    ISwitchFs fs = null;
                    if (ArcSwitchSourceHookForTestV1426 != null) fs = ArcSwitchSourceHookForTestV1426();
                    else if (ArcEarlySourceHookForTest != null) fs = ArcEarlySourceHookForTest();
                    else if (ToggleSourceHookForTest != null) fs = ToggleSourceHookForTest();
                    else { var l = new List<string>(); string kind; fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); }
                    if (fs != null)
                    {
                        ArcPresetReader.InvalidateFreshChoicesV1422();
                        choices = ArcPresetReader.ListChoices(fs);
                        ArcPresetReader.RememberChoicesV1422(fs, choices);
                        if (choices.Count > 0) ArcProfileChoicesCacheV1422.Save(choices);
                    }
                }
                catch { }
                var res = choices;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (gen != arcSwitchGenV1426) return;
                    ArcAsyncLoadsForTestV1426++;
                    if (res != null && res.Count > 0)
                    {
                        ArcPresetCacheV1426.StoreChoices(res);
                        UpdateArcProfilePickerVisibilityV1420();
                        string cur = SelectedArcKeyV1426();
                        var pick = res.FirstOrDefault(c => c.Key == cur) ?? ArcPresetReader.PickChoice(res, ArcPresetReader.SelectedChoiceKey);
                        if (pick != null && (showLoading || !ArcPresetStateV1426.Known || ArcStateDiffersV1426(pick)))
                            ApplyArcPresetChoiceV1426(pick, "live");
                        else SetArcStatusV1426(null);
                    }
                    else if (showLoading && !ArcPresetStateV1426.Known)
                    {
                        ArcPresetStateV1426.Pending = false;
                        ArcPresetStateV1426.Unavailable = true;
                        SetArcStatusV1426(null);
                        RaiseArcRowsV1426();
                    }
                    else SetArcStatusV1426(null);
                    ArcAsyncDoneForTestV1426 = true;
                }));
            });
        }

        bool ArcStateDiffersV1426(ArcWorkspaceChoice live)
        {
            var st = ModConflictDetector.Cache.ArcState;
            if (st == null || live == null) return true;
            if (st.SelectedKey != live.Key) return true;
            var a = st.EnabledHashes ?? new HashSet<ulong>();
            var b = new HashSet<ulong>((live.Hashes ?? new HashSet<ulong>()).Select(h => h & 0xFFFFFFFFFFul));
            return !a.SetEquals(b) || st.HasPreset != (live.HasPresetFile && !live.Legacy);
        }

        // Dropdown selection: never touches the Switch on the UI thread.
        public void SelectArcProfileV1426(string key, bool save)
        {
            ArcPresetReader.SelectedChoiceKey = string.IsNullOrEmpty(key) ? null : key;
            if (save) ArcProfilePrefsV1420.Save(key ?? "");
            RefreshArcProfileChoicesV1420();
            string sel = SelectedArcKeyV1426();
            ArcWorkspaceChoice cached;
            if (ArcPresetCacheV1426.TryGet(sel, out cached))
            {
                ApplyArcPresetChoiceV1426(cached, "cache");
                ArcProfileRecalcCountForTest++;
                AppendLog("ARCropolis profile/workspace switched to " + cached.Label + " from the local preset cache (instant, no Switch read on the UI thread).");
                if (!isTestMode || ArcSwitchSourceHookForTestV1426 != null || ArcEarlySourceHookForTest != null)
                    StartArcPresetBackgroundReadV1426(sel, false);
            }
            else
            {
                ArcPresetStateV1426.Known = false;
                ArcPresetStateV1426.Unavailable = false;
                ArcPresetStateV1426.Pending = true;
                ArcPresetStateV1426.PendingKey = sel;
                RaiseArcRowsV1426();
                AppendLog("ARCropolis profile/workspace switched — loading its preset in the background…");
                StartArcPresetBackgroundReadV1426(sel, true);
            }
            QueueProfileSyncV190();   // v1.9.0
        }

        // Cancel while presets are loading: revert toggles to the last known cached preset, or "—" if never loaded.
        public void CancelArcPresetLoadingV1426()
        {
            if (!ArcPresetStateV1426.Pending) return;
            arcSwitchGenV1426++;
            ArcPresetStateV1426.Pending = false;
            ArcWorkspaceChoice c;
            if (!string.IsNullOrEmpty(ArcPresetStateV1426.LastKnownKey) && ArcPresetCacheV1426.TryGet(ArcPresetStateV1426.LastKnownKey, out c))
                ApplyArcPresetChoiceV1426(c, "cache");
            else
            {
                ArcPresetStateV1426.Known = false;
                ArcPresetStateV1426.Unavailable = true;
                SetArcStatusV1426(null);
                RaiseArcRowsV1426();
            }
        }
    }
}
