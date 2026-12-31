// v1.4.27: category header "Uninstall All" with an explicit confirmation warning before anything is deleted.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    // High-contrast confirmation: category name, exact count, and the mod names that will be removed.
    public class CategoryUninstallAllDialogV1427 : Window
    {
        public static Func<string, List<string>, List<string>, bool> DecisionHookForTest = null;   // category, names, skipped -> confirm?
        public static int ShownForTest = 0;
        public static string LastCategoryForTest = "";
        public static List<string> LastNamesForTest = new List<string>();
        public bool Confirmed { get; private set; }

        public CategoryUninstallAllDialogV1427(Window owner, string category, List<string> names, List<string> skipped, List<string> warnings)
        {
            Owner = owner;
            Title = "Uninstall All — " + category;
            Width = 600; SizeToContent = SizeToContent.Height; MaxHeight = 760;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x1A));
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;
            UiThemeV1423.ApplyToWindow(this);

            var red = new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0x5C));
            var root = new StackPanel { Margin = new Thickness(20) };
            var banner = new Border { Background = new SolidColorBrush(Color.FromRgb(0x5A, 0x14, 0x1A)), BorderBrush = red, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10, 12, 10) };
            banner.Child = new TextBlock
            {
                Text = "⚠  Uninstall " + names.Count + " mod" + (names.Count == 1 ? "" : "s") + " in \"" + category + "\"?",
                Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap
            };
            root.Children.Add(banner);
            root.Children.Add(new TextBlock
            {
                Text = "These " + names.Count + " mod" + (names.Count == 1 ? "" : "s") + " will be permanently deleted from the Switch SD card:",
                Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 6), TextWrapping = TextWrapping.Wrap
            });
            var list = new StackPanel();
            foreach (var n in names) list.Children.Add(new TextBlock { Text = "•  " + n, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0xD6)), Margin = new Thickness(4, 1, 0, 1) });
            root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x21, 0x2A)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x50)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8),
                Child = new ScrollViewer { Content = list, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            if (skipped != null && skipped.Count > 0)
                root.Children.Add(new TextBlock { Text = "Kept (protected core / not uninstallable): " + string.Join(", ", skipped.ToArray()), Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x6B)), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            if (warnings != null)
                foreach (var w in warnings.Distinct())
                    root.Children.Add(new TextBlock { Text = w, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x6B)), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            root.Children.Add(new TextBlock
            {
                Text = "An automatic local backup of the removed files is made first, and personal config files are never deleted. Cancel makes no changes.",
                Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC0, 0xD0)), FontSize = 12, Margin = new Thickness(0, 10, 0, 12), TextWrapping = TextWrapping.Wrap
            });
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var confirm = new Button { Content = "Uninstall " + names.Count + " Mod" + (names.Count == 1 ? "" : "s"), Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C)), Foreground = Brushes.White, BorderBrush = red, BorderThickness = new Thickness(1), FontWeight = FontWeights.Bold };
            confirm.Click += (s, e) => { Confirmed = true; Close(); };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0), IsCancel = true, IsDefault = true,
                Background = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3C)), Foreground = Brushes.White, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold };
            cancel.Click += (s, e) => { Confirmed = false; Close(); };
            btns.Children.Add(confirm); btns.Children.Add(cancel);
            root.Children.Add(btns);
            Content = root;
        }

        public static bool Prompt(Window owner, string category, List<string> names, List<string> skipped, List<string> warnings)
        {
            ShownForTest++;
            LastCategoryForTest = category ?? "";
            LastNamesForTest = new List<string>(names ?? new List<string>());
            if (DecisionHookForTest != null) return DecisionHookForTest(category, names, skipped);
            var d = new CategoryUninstallAllDialogV1427(owner, category, names, skipped, warnings);
            d.ShowDialog();
            return d.Confirmed;
        }
    }

    public partial class MainWindow
    {
        public bool CategoryUninstallAllDoneForTestV1427 = true;
        public int CategoryUninstallAllRemovedForTestV1427 = 0;
        public bool LastCategoryUninstallConfirmedForTestV1427 = false;
        public int CategoryUninstallPresetCleanupsForTestV1427 = 0;

        // Core CFW / bootloader / access components are never removed by Uninstall All.
        public static bool IsProtectedCoreRowV1427(ComponentRow r)
        {
            if (r == null) return true;
            string id = (r.CatalogId ?? "").ToLowerInvariant();
            string n = (r.Component ?? "").ToLowerInvariant();
            string[] core = { "atmosphere", "hekate", "sigpatches", "fusee" };
            foreach (var c in core) if (id == c || n.StartsWith(c) || n.Contains(c)) return true;
            return false;
        }

        public static bool IsUninstallableRowV1427(ComponentRow r, List<CatalogEntry> catalog)
        {
            if (r == null || IsProtectedCoreRowV1427(r)) return false;
            if (string.Equals(r.OnSwitch, "no", StringComparison.OrdinalIgnoreCase)) return false;
            try { var req = UninstallEngine.BuildRequest(r, catalog); return req != null && req.TargetPaths.Count > 0; }
            catch { return false; }
        }

        void OnCategoryUninstallAllClickV1427(object sender, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button;
            if (b == null || !Equals(b.Tag, "CategoryUninstallAllV1427")) return;
            e.Handled = true;
            if (!b.IsEnabled) return;
            var gi = FindParentV1420<GroupItem>(b);
            string name = GroupNameOfV1420(gi);
            if (name == null) return;
            RunCategoryUninstallAllV1427(name, GroupRowsV1420(gi.DataContext as CollectionViewGroup));
        }

        public void RunCategoryUninstallAllV1427(string category, List<ComponentRow> rows)
        {
            var catalog = Catalog.Load();
            var all = (rows ?? new List<ComponentRow>()).Where(r => r != null).ToList();
            var targets = all.Where(r => IsUninstallableRowV1427(r, catalog)).ToList();
            var skipped = all.Where(r => !targets.Contains(r)).Select(r => r.Component ?? "").ToList();
            if (targets.Count == 0) { SetRowStatusMessage("Nothing uninstallable in " + category + "."); return; }
            if (EmulatorModeV200.On && !ConfirmEmulatorWriteV200("uninstalling " + category)) return;   // v2.0.0
            var reqs = targets.Select(r => UninstallEngine.BuildRequest(r, catalog)).ToList();
            var warnings = reqs.Select(q => q.Warning).Where(w => !string.IsNullOrEmpty(w)).ToList();
            bool confirmed = CategoryUninstallAllDialogV1427.Prompt(this, category, targets.Select(r => r.Component ?? "").ToList(), skipped, warnings);
            LastCategoryUninstallConfirmedForTestV1427 = confirmed;
            if (!confirmed)
            {
                AppendLog("Uninstall All for " + category + " cancelled. Nothing was deleted.");
                SetRowStatusMessage("Uninstall All cancelled — nothing was deleted.");
                return;
            }
            CategoryUninstallAllDoneForTestV1427 = false;
            string mode = scanModeOverride;
            SetRowStatusMessage("Uninstalling " + targets.Count + " mod(s) in " + category + "…");
            var t = new Thread(() =>
            {
                var removed = new List<ComponentRow>();
                var messages = new List<string>();
                int presetCleaned = 0;
                try
                {
                    ISwitchFs fs = ToggleSourceHookForTest != null ? ToggleSourceHookForTest() : null;
                    if (fs == null) { var l = new List<string>(); string kind; fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, l, out kind); }
                    var target = fs != null ? PushEngine.Wrap(fs, null) : null;
                    var removedArcFolders = new List<string>();
                    for (int i = 0; i < targets.Count; i++)
                    {
                        var res = UninstallEngine.Run(reqs[i], target, null);
                        messages.Add(res.Message);
                        if (res.Refused) break;
                        if (res.Ok)
                        {
                            removed.Add(targets[i]);
                            if (ArcPresetStateV1426.IsArcModsRowLoose(targets[i]))
                            {
                                string f = ModConflictDetector.ExtractModFolderName(targets[i]);
                                if (!string.IsNullOrEmpty(f)) removedArcFolders.Add(f.TrimStart('.'));
                            }
                        }
                    }
                    if (removedArcFolders.Count > 0 && fs != null && target != null)
                        presetCleaned = CleanArcPresetsV1427(fs, target, removedArcFolders);
                }
                catch (Exception ex) { messages.Add("Uninstall All failed: " + ex.Message); }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    foreach (var m in messages) if (!string.IsNullOrEmpty(m)) AppendLog(m);
                    foreach (var r in removed)
                    {
                        allRows.RemoveAll(x => x == r); switchRows.RemoveAll(x => x == r); smashRows.RemoveAll(x => x == r); viewRows.Remove(r);
                        try { ScanResultCacheV226.RemoveModV2220(r); } catch { }   // v2.2.20
                        if (ModConflictDetector.IsArcModRow(r) || r.IsCosmeticMod)
                        {
                            string folder = ModConflictDetector.ExtractModFolderName(r);
                            if (!string.IsNullOrEmpty(folder)) ModConflictDetector.Cache.RemoveMod(folder);
                        }
                    }
                    try
                    {
                        if (ModConflictDetector.Cache.HasData)
                        {
                            var updated = ModConflictDetector.ComputeCachedV2123();
                            ModConflictDetector.ApplyToRows(smashRows, updated);
                            if (activePage == AppPage.Smash) ModConflictDetector.ApplyToRows(allRows, updated);
                        }
                    }
                    catch { }
                    BuildFilterPills(); RefreshGridView(); UpdateSummary(); UpdatePushButton();
                    CategoryUninstallAllRemovedForTestV1427 = removed.Count;
                    CategoryUninstallPresetCleanupsForTestV1427 = presetCleaned;
                    string msg = "Uninstalled " + removed.Count + " of " + targets.Count + " mod(s) in " + category + " — removed from list in place (no full rescan)." +
                                 (presetCleaned > 0 ? " Cleaned " + presetCleaned + " ARCropolis preset file(s)." : "");
                    SetRowStatusMessage(msg); AppendLog(msg);
                    QueueCategoryRefreshV1420();
                    PublishFromMainV2121("uninstall");   // v2.1.21
                    CategoryUninstallAllDoneForTestV1427 = true;
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // Removes the hash40 of each uninstalled ARCropolis mod from every ARCropolis preset file.
        static int CleanArcPresetsV1427(ISwitchFs fs, IPushTarget target, List<string> folders)
        {
            var variants = new HashSet<ulong>();
            foreach (var f in folders)
                foreach (var v in new[] { "sd:/ultimate/mods/" + f, "sd:/ultimate/mods/" + f + "/", "ultimate/mods/" + f })
                    variants.Add(ArcPresetReader.Hash40(v) & 0xFFFFFFFFFFul);
            var files = new List<string>();
            Action<string, int> walk = null;
            walk = (dir, depth) =>
            {
                List<FsEntry> entries;
                try { entries = fs.List(dir); } catch { return; }
                foreach (var en in entries)
                {
                    if (en == null) continue;
                    string rel = dir.TrimEnd('/') + "/" + en.Name;
                    if (en.IsDir) { if (depth < 3) walk(rel, depth + 1); }
                    else if (!en.Name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) files.Add(rel);
                }
            };
            walk("ultimate/arcropolis", 0);
            int changedFiles = 0;
            foreach (var rel in files)
            {
                try
                {
                    var bytes = fs.ReadBytes(rel, 8 * 1024 * 1024);
                    if (bytes == null) continue;
                    string body = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Trim();
                    if (!body.StartsWith("[") || !body.EndsWith("]")) continue;
                    var tokens = ArcPresetToggleV1422.ParseTokens(body);
                    var kept = tokens.Where(tk => { ulong v; return !(ulong.TryParse(tk, out v) && variants.Contains(v & 0xFFFFFFFFFFul)); }).ToList();
                    if (kept.Count == tokens.Count) continue;
                    string tmp = Path.GetTempFileName();
                    try { File.WriteAllText(tmp, ArcPresetToggleV1422.FormatPreset(kept), new UTF8Encoding(false)); target.Put(rel, tmp); }
                    finally { try { File.Delete(tmp); } catch { } }
                    changedFiles++;
                }
                catch { }
            }
            foreach (var f in folders)
                try { ArcPresetCacheV1426.UpdateFolderAllV1427(f); } catch { }
            try { ArcPresetReader.InvalidateFreshChoicesV1422(); } catch { }
            return changedFiles;
        }
    }
}
