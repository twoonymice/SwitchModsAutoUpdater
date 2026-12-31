// v1.4.16: ARCropolis-style Mod Conflict Detector Dialog.
// Runs all scanning & disabling strictly on background threads with a live progress bar,
// live status line, Cancel button, Rescan button, .txt report export, and one-click disable actions.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace SwitchAutoUpdater
{
    public partial class ConflictDetectorDialog : Window
    {
        static readonly Brush Bg      = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1F));
        static readonly Brush Panel   = new SolidColorBrush(Color.FromRgb(0x1D, 0x22, 0x2E));
        static readonly Brush Panel2  = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3C));
        static readonly Brush Fg      = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));
        static readonly Brush Muted   = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Amber   = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        static readonly Brush Red     = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
        static readonly Brush Green   = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
        static readonly Brush Accent  = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));

        readonly Func<ISwitchFs> openSwitch;
        readonly List<ComponentRow> smashRows;
        readonly Action<string> log;
        readonly Action<ConflictScanResult, List<string>> onConflictsUpdated;
        readonly string focusModFolder;

        TextBlock summaryText, progressLabel;
        Border progressStrip;
        ProgressBar progressBar;
        ScanEtaV2217 etaV2217;   // v2.2.17
        Button cancelScanBtn, rescanBtn, exportBtn, disableAllBtn;
        StackPanel cardsPanel;

        CancellationTokenSource scanCts;
        ConflictScanResult currentResult;
        string currentSourceDesc = "";
        bool busy;

        public ConflictDetectorDialog(
            Window owner,
            Func<ISwitchFs> openSwitchFs,
            List<ComponentRow> smashModRows,
            string focusMod,
            Action<string> logCallback,
            Action<ConflictScanResult, List<string>> onUpdated)
        {
            openSwitch = openSwitchFs;
            smashRows = smashModRows ?? new List<ComponentRow>();
            focusModFolder = focusMod ?? "";
            log = logCallback ?? (s => { });
            onConflictsUpdated = onUpdated;

            Title = "Smash Mod Conflict Detector (ARCropolis)";
            Width = 780;
            Height = 620;
            MinWidth = 640;
            MinHeight = 460;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen; UiThemeV1423.ApplyToWindow(this);
            if (owner != null) Owner = owner;
            Background = Bg;
            Foreground = Fg;
            FontFamily = new FontFamily("Segoe UI");

            BuildUi();
            Closing += (s, e) => CancelScan();
            Loaded += (s, e) => StartScan(false);
        }

        void BuildUi()
        {
            var root = new DockPanel { Margin = new Thickness(16) };

            // Header
            var top = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            top.Children.Add(new TextBlock
            {
                Text = "ARCropolis Mod Conflict Detector",
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Fg
            });
            summaryText = new TextBlock
            {
                Text = "Preparing to scan enabled mods in /ultimate/mods/…",
                FontSize = 12.5,
                Foreground = Muted,
                Margin = new Thickness(0, 3, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            top.Children.Add(summaryText);

            // Live progress strip (visible while scanning or disabling)
            progressStrip = new Border
            {
                Background = Panel,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            var pDock = new DockPanel();
            cancelScanBtn = MakeBtn("Cancel", Panel2, Fg, () => CancelScan());
            cancelScanBtn.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(cancelScanBtn, Dock.Right);
            pDock.Children.Add(cancelScanBtn);

            var pStack = new StackPanel();
            progressLabel = new TextBlock { Text = "Scanning…", FontSize = 12, Foreground = Fg, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 4) };
            progressBar = new ProgressBar { Height = 8, Minimum = 0, Maximum = 1, Value = 0 };
            pStack.Children.Add(progressLabel);
            pStack.Children.Add(progressBar);
            etaV2217 = new ScanEtaV2217("conflict", null, 0, true);   // v2.2.17
            ScanEtaUiV2217.Attach(progressBar, etaV2217);
            pDock.Children.Add(pStack);
            progressStrip.Child = pDock;
            top.Children.Add(progressStrip);

            // Toolbar
            var bar = new WrapPanel();
            rescanBtn = MakeBtn("Rescan", Accent, Brushes.White, () => StartScan(true));
            rescanBtn.Margin = new Thickness(0, 0, 8, 0);
            exportBtn = MakeBtn("Export Report (.txt)", Panel2, Fg, () => ExportReport());
            exportBtn.Margin = new Thickness(0, 0, 8, 0);
            exportBtn.IsEnabled = false;
            disableAllBtn = MakeBtn("Disable All Conflicting Mods", new SolidColorBrush(Color.FromRgb(0x7A, 0x26, 0x2E)), Brushes.White, () => DisableAllConflicting());
            disableAllBtn.IsEnabled = false;
            bar.Children.Add(rescanBtn);
            bar.Children.Add(exportBtn);
            bar.Children.Add(disableAllBtn);
            top.Children.Add(bar);
            BuildSearchBarV2114(top);   // v2.1.14: search bar for finding specific conflicting mods

            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            // Bottom close button
            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var closeBtn = MakeBtn("Close", Panel2, Fg, () => Close());
            closeBtn.IsCancel = true;
            bottom.Children.Add(closeBtn);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            // Scrollable conflict cards
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            cardsPanel = new StackPanel();
            scroll.Content = cardsPanel;
            root.Children.Add(scroll);

            Content = root;
        }

        Button MakeBtn(string text, Brush bg, Brush fg, Action onClick)
        {
            var b = new Button
            {
                Content = text,
                Background = bg,
                Foreground = fg,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(11, 6, 11, 6),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            if (onClick != null) b.Click += (s, e) => onClick();   // v2.1.14: null lets the caller attach its own handler
            return b;
        }

        void CancelScan()
        {
            if (scanCts != null)
            {
                try { scanCts.Cancel(); } catch { }
            }
        }

        void SetBusyState(bool isBusy, string label)
        {
            busy = isBusy;
            progressStrip.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
            if (!string.IsNullOrEmpty(label)) progressLabel.Text = label;
            rescanBtn.IsEnabled = !isBusy;
            exportBtn.IsEnabled = !isBusy && currentResult != null;
            disableAllBtn.IsEnabled = !isBusy && currentResult != null && currentResult.HasConflicts;
        }

        void StartScan(bool forceRescan)
        {
            if (busy) return;
            CancelScan();
            scanCts = new CancellationTokenSource();
            var token = scanCts.Token;

            progressBar.IsIndeterminate = true;
            progressBar.Value = 0;
            cancelScanBtn.IsEnabled = true;
            SetBusyState(true, forceRescan ? "Rescanning /ultimate/mods/…" : "Checking /ultimate/mods/…");
            cardsPanel.Children.Clear();

            Task.Run(() =>
            {
                ConflictScanResult res = null;
                string srcDesc = "";
                string err = null;
                try
                {
                    var fs = openSwitch != null ? openSwitch() : null;
                    if (fs == null)
                    {
                        err = "Could not connect to the Switch over Wi-Fi FTP or find a Switch SD card.";
                    }
                    else
                    {
                        srcDesc = fs.Describe();
                        res = ModConflictDetector.ScanEnabledMods(fs, forceRescan, p =>
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (token.IsCancellationRequested) return;
                                progressBar.IsIndeterminate = p.TotalMods <= 0;
                                if (p.TotalMods > 0)
                                {
                                    progressBar.Maximum = p.TotalMods;
                                    progressBar.Value = Math.Min(p.ScannedMods, p.TotalMods);
                                    progressLabel.Text = "Scanning " + p.ScannedMods + " / " + p.TotalMods + ": " + p.CurrentMod + "…";
                                    if (etaV2217 == null) etaV2217 = new ScanEtaV2217("conflict", null, 0, true);
                                    etaV2217.SetMods(p.ScannedMods, p.TotalMods);
                                    etaV2217.Observe(p.ScannedMods, p.TotalMods, null);
                                }
                            }));
                        }, token);
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetBusyState(false, "");
                    if (err != null)
                    {
                        summaryText.Text = "Scan failed: " + err;
                        summaryText.Foreground = Red;
                        return;
                    }
                    if (res == null || res.Cancelled || token.IsCancellationRequested)
                    {
                        summaryText.Text = "Conflict scan cancelled.";
                        summaryText.Foreground = Muted;
                        return;
                    }

                    currentResult = res;
                    currentSourceDesc = srcDesc;
                    RenderResults();
                    if (onConflictsUpdated != null)
                        onConflictsUpdated(currentResult, new List<string>());
                }));
            });
        }

        // ---------------- v2.1.14: search, collapsed file details, Jump to ----------------
        TextBox conflictSearchBoxV2114;
        TextBlock conflictSearchPlaceholderV2114;
        Border conflictSearchClearV2114;
        string conflictSearchQueryV2114 = "";
        readonly HashSet<string> expandedFileDetailsV2114 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> shownModFoldersV2114 = new List<string>();

        /// <summary>v2.1.14: set by the main window; navigates the main mod list to the given mod folder. Returns true when found.</summary>
        public Func<string, bool> JumpToModV2114;
        public string LastJumpTargetV2114 = "";
        public bool LastJumpFoundV2114 = false;

        void BuildSearchBarV2114(StackPanel top)
        {
            var g = new Grid();
            conflictSearchBoxV2114 = new TextBox
            {
                Height = 26, Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)), Foreground = Fg, CaretBrush = Fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x50)), BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 2, 24, 2), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12.5,
                Tag = "ConflictSearchV2114", ToolTip = "Filter the conflict list by mod name (matches the mod or any mod it conflicts with)."
            };
            conflictSearchPlaceholderV2114 = new TextBlock
            {
                Text = "Search conflicting mods…", Foreground = Muted, FontSize = 12.5, Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
            };
            var clearX = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,0 L 8,8 M 8,0 L 0,8"), Stroke = Muted, StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Width = 9, Height = 9, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false, SnapsToDevicePixels = true
            };
            conflictSearchClearV2114 = new Border
            {
                Width = 20, Height = 22, Background = Brushes.Transparent, Margin = new Thickness(0, 0, 3, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand, Visibility = Visibility.Collapsed, ToolTip = "Clear search (Esc)", Child = clearX, Tag = "ConflictSearchClearV2114"
            };
            conflictSearchClearV2114.MouseLeftButtonUp += (s, e) => { conflictSearchBoxV2114.Text = ""; conflictSearchBoxV2114.Focus(); };
            conflictSearchBoxV2114.TextChanged += (s, e) =>
            {
                string t = conflictSearchBoxV2114.Text ?? "";
                conflictSearchPlaceholderV2114.Visibility = t.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                conflictSearchClearV2114.Visibility = t.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                conflictSearchQueryV2114 = t.Trim();
                if (currentResult != null && !busy) RenderResults();
            };
            conflictSearchBoxV2114.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape && conflictSearchBoxV2114.Text.Length > 0) { conflictSearchBoxV2114.Text = ""; e.Handled = true; }
            };
            g.Children.Add(conflictSearchBoxV2114);
            g.Children.Add(conflictSearchPlaceholderV2114);
            g.Children.Add(conflictSearchClearV2114);
            top.Children.Add(new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 8, 0, 0), Child = g });
        }

        static string DetailKeyV2114(string owner, string other)
        {
            return (owner ?? "").ToLowerInvariant() + "\n" + (other ?? "").ToLowerInvariant();
        }

        bool EntryMatchesSearchV2114(ModConflictEntry entry)
        {
            if (string.IsNullOrEmpty(conflictSearchQueryV2114)) return true;
            string[] terms = conflictSearchQueryV2114.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var names = new StringBuilder();
            names.Append(entry.ModFolder ?? "").Append('\n').Append(entry.DisplayName ?? "");
            foreach (var o in entry.ConflictingMods) names.Append('\n').Append(o ?? "");
            string hay = names.ToString();
            foreach (var t in terms)
                if (hay.IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        Button MakeJumpBtnV2114(string folder)
        {
            string target = folder;
            var b = MakeBtn("Jump to", Accent, Brushes.White, () => JumpToModFolderV2114(target));
            b.FontSize = 11;
            b.Padding = new Thickness(8, 2, 8, 2);
            b.Margin = new Thickness(6, 0, 0, 0);
            b.Tag = "ConflictJumpV2114";
            b.ToolTip = "Go to \"" + target + "\" in the main mod list to keep or disable it.";
            return b;
        }

        public bool JumpToModFolderV2114(string folder)
        {
            LastJumpTargetV2114 = folder ?? "";
            bool found = false;
            try { if (JumpToModV2114 != null) found = JumpToModV2114(folder); }
            catch (Exception ex) { log("Jump to mod failed: " + ex.Message); }
            LastJumpFoundV2114 = found;
            if (found)
            {
                // Step the dialog aside so the selected mod is visible in the main list.
                try { if (WindowState != WindowState.Minimized) WindowState = WindowState.Minimized; } catch { }
                try { if (Owner != null) { if (Owner.WindowState == WindowState.Minimized) Owner.WindowState = WindowState.Normal; Owner.Activate(); } } catch { }
            }
            else
            {
                summaryText.Text = "Could not find \"" + (folder ?? "") + "\" in the main mod list.";
                summaryText.Foreground = Amber;
            }
            return found;
        }

        // Test hooks (no modal dialogs).
        public void SetSearchForTestV2114(string text) { if (conflictSearchBoxV2114 != null) conflictSearchBoxV2114.Text = text ?? ""; }
        public List<string> ShownModFoldersForTestV2114 { get { return new List<string>(shownModFoldersV2114); } }
        public bool HasSearchBoxForTestV2114 { get { return conflictSearchBoxV2114 != null; } }
        public bool IsFileDetailExpandedForTestV2114(string owner, string other) { return expandedFileDetailsV2114.Contains(DetailKeyV2114(owner, other)); }
        public int VisibleFileDetailBoxesForTestV2114()
        {
            int n = 0;
            foreach (var tb in FindDetailBoxesV2114(cardsPanel)) if (tb.Visibility == Visibility.Visible) n++;
            return n;
        }
        static IEnumerable<TextBox> FindDetailBoxesV2114(DependencyObject root)
        {
            if (root == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                var tb = c as TextBox;
                if (tb != null && Convert.ToString(tb.Tag) == "ConflictFilesV2114") yield return tb;
                foreach (var x in FindDetailBoxesV2114(c)) yield return x;
            }
        }
        public bool ToggleShowMoreForTestV2114(string owner, string other)
        {
            foreach (var b in FindButtonsV2114(cardsPanel))
            {
                var key = b.Tag as string[];
                if (key != null && key.Length == 3 && key[0] == "ConflictShowMoreV2114"
                    && string.Equals(key[1], owner, StringComparison.OrdinalIgnoreCase) && string.Equals(key[2], other, StringComparison.OrdinalIgnoreCase))
                {
                    b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    return true;
                }
            }
            return false;
        }
        public bool ClickJumpForTestV2114(string folder)
        {
            foreach (var b in FindButtonsV2114(cardsPanel))
            {
                if (Convert.ToString(b.Tag) == "ConflictJumpV2114" && Convert.ToString(b.ToolTip).IndexOf("\"" + folder + "\"", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    return true;
                }
            }
            return false;
        }
        public int JumpButtonCountForTestV2114()
        {
            int n = 0;
            foreach (var b in FindButtonsV2114(cardsPanel)) if (Convert.ToString(b.Tag) == "ConflictJumpV2114") n++;
            return n;
        }
        static IEnumerable<Button> FindButtonsV2114(DependencyObject root)
        {
            if (root == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                var b = c as Button;
                if (b != null) yield return b;
                foreach (var x in FindButtonsV2114(c)) yield return x;
            }
        }

        void RenderResults()
        {
            cardsPanel.Children.Clear();
            shownModFoldersV2114.Clear();
            exportBtn.IsEnabled = currentResult != null;
            disableAllBtn.IsEnabled = currentResult != null && currentResult.HasConflicts;

            if (currentResult == null)
            {
                summaryText.Text = "No scan results yet.";
                summaryText.Foreground = Muted;
                return;
            }

            if (!currentResult.HasConflicts)
            {
                summaryText.Text = "No mod conflicts detected across " + currentResult.TotalEnabledMods + " enabled mod" + (currentResult.TotalEnabledMods == 1 ? "" : "s") + " in /ultimate/mods/.";
                summaryText.Foreground = Green;
                var okCard = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Margin = new Thickness(0, 6, 0, 0) };
                okCard.Child = new TextBlock
                {
                    Text = "All " + currentResult.TotalEnabledMods + " enabled ARCropolis mod(s) have non-overlapping file paths.",
                    Foreground = Green,
                    FontSize = 13
                };
                cardsPanel.Children.Add(okCard);
                return;
            }

            summaryText.Text = currentResult.ByMod.Count + " conflicting mod(s) found across " + currentResult.TotalEnabledMods
                + " enabled mods (" + currentResult.OverlappingFiles.Count + " overlapping file path" + (currentResult.OverlappingFiles.Count == 1 ? "" : "s") + ").";
            summaryText.Foreground = Amber;

            var ordered = currentResult.ByMod.Values
                .OrderByDescending(e => !string.IsNullOrEmpty(focusModFolder) && string.Equals(e.ModFolder, focusModFolder, StringComparison.OrdinalIgnoreCase))
                .ThenBy(e => e.ModFolder, StringComparer.OrdinalIgnoreCase)
                .ToList();

            int shownCount = 0;
            foreach (var entry in ordered)
            {
                if (!EntryMatchesSearchV2114(entry)) continue;
                shownCount++;
                shownModFoldersV2114.Add(entry.ModFolder);
                bool isFocused = !string.IsNullOrEmpty(focusModFolder) && string.Equals(entry.ModFolder, focusModFolder, StringComparison.OrdinalIgnoreCase);
                var card = new Border
                {
                    Background = Panel,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12),
                    Margin = new Thickness(0, 0, 0, 10),
                    BorderThickness = new Thickness(isFocused ? 1.5 : 1),
                    BorderBrush = isFocused ? Amber : Panel2
                };

                var stack = new StackPanel();
                var headerDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };

                var btnPanel = new StackPanel { Orientation = Orientation.Horizontal };
                string modFolderCopy = entry.ModFolder;
                var othersCopy = new List<string>(entry.ConflictingMods);

                var keepBtn = MakeBtn("Keep This & Disable Others", new SolidColorBrush(Color.FromRgb(0x1F, 0x7A, 0x4C)), Brushes.White, () => DisableModFolders(othersCopy, "Keep " + modFolderCopy));
                keepBtn.FontSize = 11.5;
                keepBtn.Padding = new Thickness(9, 4, 9, 4);
                keepBtn.Margin = new Thickness(0, 0, 6, 0);

                var disBtn = MakeBtn("Disable", Panel2, Red, () => DisableModFolders(new List<string> { modFolderCopy }, "Disable " + modFolderCopy));
                disBtn.FontSize = 11.5;
                disBtn.Padding = new Thickness(9, 4, 9, 4);

                btnPanel.Children.Add(keepBtn);
                btnPanel.Children.Add(disBtn);
                DockPanel.SetDock(btnPanel, Dock.Right);
                headerDock.Children.Add(btnPanel);

                var titleStack = new StackPanel();
                var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
                titleRow.Children.Add(new TextBlock
                {
                    Text = entry.ModFolder,
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = isFocused ? Amber : Fg,
                    VerticalAlignment = VerticalAlignment.Center
                });
                titleRow.Children.Add(MakeJumpBtnV2114(entry.ModFolder));   // v2.1.14
                titleStack.Children.Add(titleRow);
                titleStack.Children.Add(new TextBlock
                {
                    Text = "Conflicts with: " + string.Join(", ", entry.ConflictingMods.ToArray()) + "  (" + entry.TotalOverlappingFiles + " overlapping file" + (entry.TotalOverlappingFiles == 1 ? "" : "s") + ")",
                    FontSize = 12,
                    Foreground = Muted,
                    TextWrapping = TextWrapping.Wrap
                });
                headerDock.Children.Add(titleStack);
                stack.Children.Add(headerDock);

                // v2.1.14: one row per conflicting mod, with Jump to + Show more; file paths collapsed by default.
                foreach (var kv in entry.OverlappingFilesByMod.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    string ownerName = entry.ModFolder;
                    string otherName = kv.Key;
                    var files = kv.Value ?? new List<string>();
                    string dkey = DetailKeyV2114(ownerName, otherName);
                    bool expanded = expandedFileDetailsV2114.Contains(dkey);

                    var rowDock = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                    var right = new StackPanel { Orientation = Orientation.Horizontal };
                    var showBtn = MakeBtn(expanded ? "Show less" : "Show more", Panel2, Fg, null);
                    showBtn.FontSize = 11;
                    showBtn.Padding = new Thickness(8, 2, 8, 2);
                    showBtn.Tag = new string[] { "ConflictShowMoreV2114", ownerName, otherName };
                    showBtn.ToolTip = "Show or hide the " + files.Count + " individual conflicting file path" + (files.Count == 1 ? "" : "s") + " shared with \"" + otherName + "\".";
                    right.Children.Add(showBtn);
                    right.Children.Add(MakeJumpBtnV2114(otherName));
                    DockPanel.SetDock(right, Dock.Right);
                    rowDock.Children.Add(right);
                    rowDock.Children.Add(new TextBlock
                    {
                        Text = "vs. " + otherName + "  (" + files.Count + " file" + (files.Count == 1 ? "" : "s") + ")",
                        FontSize = 12,
                        Foreground = Fg,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    stack.Children.Add(rowDock);

                    var fsb = new StringBuilder();
                    foreach (var f in files) fsb.AppendLine("  " + f);
                    var fileBox = new TextBox
                    {
                        IsReadOnly = true,
                        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x14)),
                        Foreground = new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A)),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11,
                        BorderThickness = new Thickness(0),
                        MaxHeight = 140,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Padding = new Thickness(6),
                        Margin = new Thickness(0, 0, 0, 4),
                        Text = fsb.ToString().TrimEnd(),
                        Tag = "ConflictFilesV2114",
                        Visibility = expanded ? Visibility.Visible : Visibility.Collapsed
                    };
                    var capturedBtn = showBtn;
                    var capturedBox = fileBox;
                    showBtn.Click += (s, e) =>
                    {
                        bool nowExpanded = !expandedFileDetailsV2114.Contains(dkey);
                        if (nowExpanded) expandedFileDetailsV2114.Add(dkey); else expandedFileDetailsV2114.Remove(dkey);
                        capturedBox.Visibility = nowExpanded ? Visibility.Visible : Visibility.Collapsed;
                        capturedBtn.Content = nowExpanded ? "Show less" : "Show more";
                    };
                    stack.Children.Add(fileBox);
                }

                card.Child = stack;
                cardsPanel.Children.Add(card);
            }

            if (!string.IsNullOrEmpty(conflictSearchQueryV2114))
            {
                summaryText.Text = summaryText.Text + "  Showing " + shownCount + " of " + ordered.Count + " for \"" + conflictSearchQueryV2114 + "\".";
                if (shownCount == 0)
                {
                    var none = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Margin = new Thickness(0, 6, 0, 0) };
                    none.Child = new TextBlock { Text = "No conflicting mods match \"" + conflictSearchQueryV2114 + "\".", Foreground = Muted, FontSize = 13 };
                    cardsPanel.Children.Add(none);
                }
            }
        }
        void ExportReport()
        {
            if (currentResult == null) return;
            var sfd = new SaveFileDialog
            {
                Title = "Export ARCropolis Conflict Report",
                Filter = "Text file (*.txt)|*.txt|All files (*.*)|*.*",
                FileName = "smash_conflicts_report.txt",
                InitialDirectory = Directory.Exists(Program.BaseDir) ? Program.BaseDir : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };
            if (sfd.ShowDialog(this) != true) return;
            try
            {
                ModConflictDetector.ExportReportToFile(currentResult, sfd.FileName, currentSourceDesc);
                log("Exported conflict report to " + sfd.FileName);
                MessageBox.Show(this, "Conflict report saved to:\n" + sfd.FileName, "Report Exported", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not save report:\n" + ex.Message, "Export Failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        void DisableAllConflicting()
        {
            if (busy || currentResult == null || !currentResult.HasConflicts) return;
            var all = currentResult.ByMod.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            var confirm = MessageBox.Show(
                this,
                "Move all " + all.Count + " conflicting mod(s) to ultimate/disabled_mods/?\n\n" + string.Join("\n", all.Take(15).ToArray()) + (all.Count > 15 ? "\n…" : ""),
                "Disable All Conflicting Mods",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (confirm != MessageBoxResult.Yes) return;
            DisableModFolders(all, "Disable all conflicting mods");
        }

        void DisableModFolders(List<string> folders, string label)
        {
            if (busy || folders == null || folders.Count == 0) return;
            var unique = folders.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            progressBar.IsIndeterminate = false;
            progressBar.Maximum = unique.Count;
            progressBar.Value = 0;
            cancelScanBtn.IsEnabled = false;
            SetBusyState(true, label + "…");

            Task.Run(() =>
            {
                var disabledOk = new List<string>();
                string err = null;
                try
                {
                    var fs = openSwitch != null ? openSwitch() : null;
                    if (fs == null)
                    {
                        err = "Could not connect to the Switch over Wi-Fi FTP or find a Switch SD card.";
                    }
                    else
                    {
                        var target = PushEngine.Wrap(fs, null);
                        for (int i = 0; i < unique.Count; i++)
                        {
                            string folder = unique[i];
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                progressBar.Value = i + 1;
                                progressLabel.Text = "Disabling " + (i + 1) + " / " + unique.Count + ": " + folder + "…";
                            }));
                            var row = FindOrSyntheticRow(folder);
                            var res = DisableToggle.Run(row, target, m => Dispatcher.BeginInvoke(new Action(() => log(m))));
                            if (res.Ok)
                            {
                                disabledOk.Add(folder);
                                ModConflictDetector.Cache.RemoveMod(folder);
                            }
                            else
                            {
                                err = res.Message;
                                if (res.Refused) break;
                            }
                        }
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                var updated = ModConflictDetector.ComputeCachedV2123();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetBusyState(false, "");
                    currentResult = updated;
                    RenderResults();
                    if (onConflictsUpdated != null)
                        onConflictsUpdated(currentResult, disabledOk);
                    if (!string.IsNullOrEmpty(err) && Program.SelfTestRunV1422) LastErrorForTestV2121 = err; else if (!string.IsNullOrEmpty(err))
                        MessageBox.Show(this, err, "Disable Conflict", MessageBoxButton.OK, MessageBoxImage.Warning);
                }));
            });
        }

        ComponentRow FindOrSyntheticRow(string folder)
        {
            foreach (var r in smashRows)
            {
                if (string.Equals(ModConflictDetector.ExtractModFolderName(r), folder, StringComparison.OrdinalIgnoreCase))
                    return r;
            }
            return new ComponentRow
            {
                Component = folder,
                ModFolder = folder,
                Category = "Cosmetic Mod",
                IsCosmeticMod = true,
                OnSwitch = "yes",
                SwitchPath = "ultimate/mods/" + folder
            };
        }
    }
}
