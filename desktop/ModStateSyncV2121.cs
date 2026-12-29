// v2.1.21 (Eric): one shared mod-state notifier. Every place that enables, disables, installs, reverts,
// uninstalls or edits a mod publishes here; the main list (Details + Gallery), the Conflict Detector, all
// Sounds Manager tabs and the open sound view subscribe, so conflict counts never stay stale.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed class ModStateChangeV2121
    {
        public string Root = "", Reason = "";
        public bool FromMain;                 // the main list already updated its own rows
        public List<string> Folders = new List<string>();
    }

    public static class ModStateBusV2121
    {
        static readonly object gate = new object();
        static readonly List<Action<ModStateChangeV2121>> subs = new List<Action<ModStateChangeV2121>>();
        public static int PublishedCount;

        public static void Subscribe(Action<ModStateChangeV2121> a) { lock (gate) if (a != null && !subs.Contains(a)) subs.Add(a); }
        public static void Unsubscribe(Action<ModStateChangeV2121> a) { lock (gate) subs.Remove(a); }

        public static void Publish(string root, string reason, bool fromMain, params string[] folders)
        {
            var c = new ModStateChangeV2121 { Root = root ?? "", Reason = reason ?? "", FromMain = fromMain };
            if (folders != null) c.Folders.AddRange(folders.Where(f => !string.IsNullOrEmpty(f)));
            SoundsScanCacheV2123.OnChange(c);
            if (Program.SelfTestRunV1422 && !MainWindow.ModSyncInSelfTestV2121) c.Folders.Clear();
            foreach (var f in c.Folders) SyncCache(c.Root, f, reason == "files");
            ManagerConflictCountsV2115.Clear();
            Interlocked.Increment(ref PublishedCount);
            Action<ModStateChangeV2121>[] all;
            lock (gate) all = subs.ToArray();
            foreach (var s in all) { try { s(c); } catch { } }
        }

        public static Func<string> RootProvider;

        // A mod's files were replaced (revert / update).
        public static void PublishFiles(ComponentRow row, string reason)
        {
            try
            {
                if (row == null || !ModConflictDetector.IsArcModRow(row)) return;
                if (Program.SelfTestRunV1422 && !MainWindow.ModSyncInSelfTestV2121) return;
                string root = RootProvider != null ? (RootProvider() ?? "") : "";
                string f = ModConflictDetector.ExtractModFolderName(row);
                if (!string.IsNullOrEmpty(f)) SyncCache(root, f, true);
                Publish(root, reason, false, f);
            }
            catch { }
        }

        // Brings one folder of the conflict index in line with the disk.
        static void SyncCache(string root, string folder, bool rescan)
        {
            try
            {
                var cache = ModConflictDetector.Cache;
                if (!cache.HasData || string.IsNullOrEmpty(root) || !Directory.Exists(Path.Combine(root, "ultimate"))) return;
                string on = Path.Combine(root, "ultimate", "mods", folder);
                if (!Directory.Exists(on)) { cache.RemoveMod(folder); return; }
                HashSet<string> have;
                if (rescan || !cache.TryGetModFiles(folder, out have))
                    cache.UpsertMod(folder, ModConflictDetector.ScanLocalDirectory(on, CancellationToken.None));
            }
            catch { }
        }
    }

    public partial class ConflictDetectorDialog
    {
        Action<ModStateChangeV2121> syncV2121;

        internal void DisableForTestV2121(string folder) { DisableModFolders(new List<string> { folder }, "Disable"); }
        internal string LastErrorForTestV2121 = "";
        internal bool ReadyForTestV2121 { get { return !busy && currentResult != null; } }

        internal void AttachModSyncV2121()
        {
            if (syncV2121 != null) return;
            var coV2123 = SoundsScanCacheV2123.Active ? new RefreshCoalescerV2123(Dispatcher, 60, () =>
            {
                try
                {
                    if (busy || currentResult == null || !ModConflictDetector.Cache.HasData) return;
                    currentResult = ModConflictDetector.ComputeCachedV2123();
                    RenderResults();
                }
                catch { }
            }) : null;
            syncV2121 = c =>
            {
                if (c.Reason == "detector") return;
                if (coV2123 != null) { coV2123.Request(); return; }
                try
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    {
                        try
                        {
                            if (busy || currentResult == null || !ModConflictDetector.Cache.HasData) return;
                            currentResult = ModConflictDetector.ComputeCachedV2123();
                            RenderResults();
                        }
                        catch { }
                    }));
                }
                catch { }
            };
            ModStateBusV2121.Subscribe(syncV2121);
            Closed += (s, e) => { ModStateBusV2121.Unsubscribe(syncV2121); if (coV2123 != null) coV2123.Stop(); };
        }
    }

    public sealed partial class ToolRevampHostV216
    {
        bool paneMirroringV2121;
        internal bool KeepCountsV2121;
        internal string statusHeldV2121 = "";

        public void HoldStatusV2121(string text) { statusHeldV2121 = text ?? ""; if (status != null) status.Text = statusHeldV2121; }
        public string StatusForTestV2121 { get { return status != null ? status.Text : ""; } }

        // Refresh after an outside change, keeping the selected mod.
        public void SyncRefreshV2121()
        {
            if (refresh == null) return;
            var sel = list.SelectedItem as ListBoxItem;
            string name = ModNameOfV217(sel), key = sel != null ? KeyOfV217(sel) : "";
            string held = status != null && status.Text == statusHeldV2121 ? statusHeldV2121 : "";
            refresh();
            if (sel != null)
            {
                var same = list.Items.OfType<ListBoxItem>().Where(li => string.Equals(ModNameOfV217(li), name, StringComparison.OrdinalIgnoreCase)).ToList();
                var pick = same.FirstOrDefault(li => KeyOfV217(li) == key) ?? same.FirstOrDefault();
                if (pick != null) { list.SelectedItem = pick; SyncCards(); UpdatePane(); UpdateActionsV217(); }
            }
            if (held.Length > 0) status.Text = held;
        }

        public void UninstallModV2121(string folder, string path, Action after)
        {
            if (Bridge == null || Bridge.RowFor == null || Bridge.Uninstall == null) return;
            var r = Bridge.RowFor(folder, path);
            if (r != null) Bridge.Uninstall(r, after);
        }
    }

    public partial class MainWindow
    {
        Action<ModStateChangeV2121> modSyncV2121;
        readonly HashSet<string> pendingFoldersV2121 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string pendingRootV2121 = "";
        bool modSyncQueuedV2121, modSyncExternalV2121;
        internal int ModSyncRunsForTestV2121;
        internal static bool ModSyncInSelfTestV2121;

        public void PublishFromMainV2121(string reason)
        {
            if (Program.SelfTestRunV1422 && !ModSyncInSelfTestV2121) return;
            ModStateBusV2121.Publish("", reason, true);
        }

        void PublishExternalV2121(string root, string reason, params string[] folders) { if (Program.SelfTestRunV1422 && !ModSyncInSelfTestV2121) return; ModStateBusV2121.Publish(root, reason, false, folders); }

        string lastWorkspaceV2121;
        void PublishWorkspaceV2121(string key)
        {
            key = key ?? "";
            bool changed = lastWorkspaceV2121 != null && lastWorkspaceV2121 != key;
            lastWorkspaceV2121 = key;
            if (changed) PublishFromMainV2121("workspace");
        }

        void HookModSyncV2121()
        {
            if (modSyncV2121 != null) return;
            modSyncV2121 = c =>
            {
                try
                {
                    if (Dispatcher.HasShutdownStarted) return;
                    lock (pendingFoldersV2121)
                    {
                        if (!c.FromMain)
                        {
                            modSyncExternalV2121 = true;
                            if (c.Root.Length > 0) pendingRootV2121 = c.Root;
                            foreach (var f in c.Folders) pendingFoldersV2121.Add(f);
                        }
                        if (modSyncQueuedV2121) return;
                        modSyncQueuedV2121 = true;
                    }
                    Dispatcher.BeginInvoke(new Action(RunModSyncV2121));
                }
                catch { }
            };
            ModStateBusV2121.Subscribe(modSyncV2121);
            Func<string> provider = ToolSdRootV1514;
            ModStateBusV2121.RootProvider = provider;
            Closed += (s, e) => { ModStateBusV2121.Unsubscribe(modSyncV2121); if (ModStateBusV2121.RootProvider == provider) ModStateBusV2121.RootProvider = null; };
        }

        void RunModSyncV2121()
        {
            bool external; string root; List<string> folders;
            lock (pendingFoldersV2121)
            {
                modSyncQueuedV2121 = false;
                external = modSyncExternalV2121; modSyncExternalV2121 = false;
                root = pendingRootV2121; folders = pendingFoldersV2121.ToList(); pendingFoldersV2121.Clear();
            }
            var syncSw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                ModSyncRunsForTestV2121++;
                if (!external) { if (galleryModeV1780 && (!Program.SelfTestRunV1422 || ModSyncInSelfTestV2121)) RefreshGalleryV1780(); return; }
                if (root.Length > 0 && folders.Count > 0) SyncFolderRowsV2121(root, new HashSet<string>(folders, StringComparer.OrdinalIgnoreCase));
                ReconcileArcRowsV1426();
                ApplyRowFilter();
                UpdateSummary();
            }
            catch { }
            finally { PerfLogV2123.Time("main-refresh", syncSw, folders.Count + " folder(s)"); }
        }

        // Folder-mode toggles made outside the main list move ultimate/mods/<x> to ultimate/disabled_mods/<x>.
        void SyncFolderRowsV2121(string root, HashSet<string> folders)
        {
            foreach (var r in smashRows.Concat(allRows).Distinct().ToList())
            {
                if (r == null || !ModConflictDetector.IsArcModRow(r)) continue;
                string f = ModConflictDetector.ExtractModFolderName(r);
                if (!folders.Contains(f)) continue;
                bool on = Directory.Exists(Path.Combine(root, "ultimate", "mods", f));
                bool off = Directory.Exists(Path.Combine(root, "ultimate", "disabled_mods", f));
                string p = (r.SwitchPath ?? "").Replace('\\', '/');
                bool rowInDisabled = p.IndexOf("disabled_mods/", StringComparison.OrdinalIgnoreCase) >= 0;
                if (off && !on && !rowInDisabled)
                {
                    r.ArcDisabledByPresetV1422 = false;
                    r.SwitchPath = DisableToggle.CosmeticDisabledDir + "/" + f; r.IsDisabled = true;
                    DisableToggle.MarkDisabled(r); r.RaiseToggleChanged();
                }
                else if (on && !off && rowInDisabled)
                {
                    r.SwitchPath = "ultimate/mods/" + f; r.IsDisabled = false; r.Installed = "Installed";
                    r.Status = LinkedStatusRule.IsLinked(r) ? "Up to date (GameBanana)" : "Installed";
                    r.StatusKind = "ok"; r.Compat = "SSBU 13.0.5 (ARCropolis)"; r.RaiseToggleChanged();
                }
            }
        }

        // Coalesced refresh of every Sounds Manager tab plus the open sound view.
        void HookSoundsSyncV2121(Window win, List<ToolRevampHostV216> hosts)
        {
            bool queued = false, closed = false;
            Action<ModStateChangeV2121> h = null;
            h = c =>
            {
                if (closed) return;
                if (queued) return;
                Dispatcher d = win.Dispatcher;
                if (!d.CheckAccess()) { d.BeginInvoke(new Action(() => h(c))); return; }
                queued = true;

                d.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    queued = false;
                    if (closed || d.HasShutdownStarted) return;
                    RefreshAllSoundsTabsV2121(hosts);
                    if (SoundViewV2120 != null && ReferenceEquals(soundWinV2120, win)) { try { SoundViewV2120.SyncModStateV2121(""); } catch { } }
                }));
            };
            ModStateBusV2121.Subscribe(h);
            win.Closed += (s, e) => { closed = true; ModStateBusV2121.Unsubscribe(h); };
        }

        internal void RefreshAllSoundsTabsV2121(List<ToolRevampHostV216> hosts)
        {
            ManagerConflictCountsV2115.Clear();
            foreach (var h in hosts)
            {
                if (h == null) continue;
                h.KeepCountsV2121 = true;   // one conflict computation for all four tabs
                try { h.SyncRefreshV2121(); } catch { }
                finally { h.KeepCountsV2121 = false; }
            }
            ManagerConflictCountsV2115.Clear();
        }

        internal SoundViewActionsV2121 MakeSoundActionsV2121(ToolRevampHostV216 host, Window win, string modName)
        {
            string root = host.Bridge != null ? host.Bridge.Root : "";
            Func<string, string> folderOf = p => { try { string n = Path.GetFileName((p ?? "").TrimEnd('\\', '/')); return string.IsNullOrEmpty(n) ? modName : n; } catch { return modName; } };
            return new SoundViewActionsV2121
            {
                IsModEnabled = p => WorkspaceStateV217.Read(root, null).IsEnabled(p),
                ToggleMod = (p, wasOn) =>
                {
                    string msg = "Nothing was changed.";
                    SdWriteGuardV162("Toggling mod", () => { msg = WorkspaceStateV217.ToggleWithConflictWarningV2116(win, root, p, folderOf(p), wasOn, null); host.HoldStatusV2121(msg); });
                    return msg;
                },
                UninstallMod = (p, after) => host.UninstallModV2121(folderOf(p), p, after),
                FindMod = () =>
                {
                    foreach (var sub in new[] { "mods", "disabled_mods" })
                    {
                        string c = Path.Combine(root, "ultimate", sub, modName);
                        if (Directory.Exists(c)) return c;
                    }
                    return "";
                },
                Guard = (why, a) => SdWriteGuardV162(why, a),
                Confirm = q => ConfirmV1514(win, q),
                Changed = () => ModStateBusV2121.Publish(root, "files", false, SoundViewV2120 != null ? folderOf(SoundViewV2120.ModPath) : modName)
            };
        }
    }
}
