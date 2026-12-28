// v1.4.16: Pre-Enable & Pre-Install Mod Conflict Warning dialog + non-blocking scan progress dialog.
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

namespace SwitchAutoUpdater
{
    public enum ConflictWarningDecision
    {
        Cancel,
        DisableConflictingAndProceed,
        ProceedAnyway
    }

    public class ConflictWarningContext
    {
        public string ModName = "";
        public bool IsInstall;
        public Dictionary<string, List<string>> ConflictsByMod = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public List<string> AllOverlappingFiles = new List<string>();
    }

    public class ConflictWarningDialog : Window
    {
        // Unit/self-test hook: bypasses modal UI when set.
        public static Func<ConflictWarningContext, ConflictWarningDecision> DecisionHookForTest = null;

        public ConflictWarningDecision Decision { get; private set; }

        // v2.1.16: frozen. The pre-Enable check reads DecisionHookForTest on the toggle's background thread, which runs this
        // type's static initializer there; unfrozen brushes created on that thread threw
        // "Cannot use a DependencyObject that belongs to a different thread than its parent Freezable" when the dialog
        // was then built on the UI thread ("Could not change <mod>: ...").
        static readonly Brush Bg      = Frozen(0x14, 0x17, 0x1F);
        static readonly Brush Panel   = Frozen(0x1D, 0x22, 0x2E);
        static readonly Brush Panel2  = Frozen(0x27, 0x2D, 0x3C);
        static readonly Brush Fg      = Frozen(0xEC, 0xEF, 0xF4);
        static readonly Brush Muted   = Frozen(0x9A, 0xA1, 0xB2);
        static readonly Brush Amber   = Frozen(0xFB, 0xBF, 0x24);
        static readonly Brush Accent  = Frozen(0x4C, 0x8D, 0xFF);
        static readonly Brush Green   = Frozen(0x1F, 0x7A, 0x4C);
        static readonly Brush DetailBg = Frozen(0x0E, 0x10, 0x14);
        static readonly Brush DetailFg = Frozen(0xFD, 0xE6, 0x8A);

        static Brush Frozen(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        public static bool StaticBrushesFrozenForTestV2116
        {
            get { return Bg.IsFrozen && Panel.IsFrozen && Panel2.IsFrozen && Fg.IsFrozen && Muted.IsFrozen && Amber.IsFrozen && Accent.IsFrozen && Green.IsFrozen; }
        }

        public ConflictWarningDialog(Window owner, ConflictWarningContext ctx)
        {
            Decision = ConflictWarningDecision.Cancel;
            string verb = ctx.IsInstall ? "Install" : "Enable";
            Title = (ctx.IsInstall ? "Mod Conflict Warning" : "Conflict warning") + " — " + ctx.ModName;   // v2.1.16
            Width = 600;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 640;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen; UiThemeV1423.ApplyToWindow(this);
            if (owner != null) Owner = owner;
            Background = Bg;
            Foreground = Fg;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };

            root.Children.Add(new TextBlock
            {
                Text = ctx.IsInstall ? "Mod Conflict Warning" : "Conflict warning",
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Amber,
                Margin = new Thickness(0, 0, 0, 6)
            });

            int modCount = ctx.ConflictsByMod != null ? ctx.ConflictsByMod.Count : 0;
            int fileCount = ctx.AllOverlappingFiles != null ? ctx.AllOverlappingFiles.Count : 0;
            root.Children.Add(new TextBlock
            {
                Text = "\"" + ctx.ModName + "\" overlaps with " + modCount + " currently enabled mod" + (modCount == 1 ? "" : "s")
                    + " (" + fileCount + " overlapping file" + (fileCount == 1 ? "" : "s") + "). Enabling both can cause broken skins, missing textures, or crashes in Smash.",
                FontSize = 13,
                Foreground = Fg,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });

            // v2.1.16 (Eric): pre-Enable warning lists the conflicting enabled mods with their shared file count;
            // the individual shared files are collapsed behind an optional "Show files" toggle.
            var listPanel = new StackPanel { Tag = "ConflictWarningListV2116" };
            var filesPanel = new StackPanel { Tag = "ConflictWarningFilesV2116", Visibility = ctx.IsInstall ? Visibility.Visible : Visibility.Collapsed };
            if (ctx.ConflictsByMod != null)
            {
                foreach (var kv in ctx.ConflictsByMod.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    var files = kv.Value ?? new List<string>();
                    listPanel.Children.Add(new TextBlock
                    {
                        Text = kv.Key + "   (" + files.Count + " shared file" + (files.Count == 1 ? "" : "s") + ")",
                        Foreground = DetailFg, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 2),
                        Tag = "ConflictWarningModV2116"
                    });
                    var sb = new StringBuilder();
                    sb.AppendLine(kv.Key + ":");
                    foreach (var f in files) sb.AppendLine("  - " + f);
                    filesPanel.Children.Add(new TextBlock { Text = sb.ToString().TrimEnd(), Foreground = DetailFg, FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Margin = new Thickness(8, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
                }
            }
            var listBox = new Border { Background = DetailBg, CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 6, 10, 6), Child = listPanel };
            root.Children.Add(listBox);
            var showFiles = new Button
            {
                Content = ctx.IsInstall ? "Hide files" : "Show files",
                Background = Panel2, Foreground = Accent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Cursor = System.Windows.Input.Cursors.Hand,
                Tag = "ConflictWarningShowFilesV2116"
            };
            showFiles.Click += delegate
            {
                bool show = filesPanel.Visibility != Visibility.Visible;
                filesPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                showFiles.Content = show ? "Hide files" : "Show files";
            };
            root.Children.Add(showFiles);
            var filesScroll = new ScrollViewer { Content = filesPanel, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 0) };
            root.Children.Add(filesScroll);
            root.Children.Add(new Border { Height = 12 });


            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            var btnSwap = MakeBtn(ctx.IsInstall ? verb + " & Disable Conflicting Mod(s)" : "Disable conflicting mod(s) & enable this one", Green, Brushes.White, () =>
            {
                Decision = ConflictWarningDecision.DisableConflictingAndProceed;
                DialogResult = true;
                Close();
            });
            btnSwap.ToolTip = "Moves the conflicting enabled mod(s) to ultimate/disabled_mods/ and proceeds.";

            var btnAnyway = MakeBtn(ctx.IsInstall ? verb + " Anyway" : "Enable anyway", Panel2, Amber, () =>
            {
                Decision = ConflictWarningDecision.ProceedAnyway;
                DialogResult = true;
                Close();
            });
            btnAnyway.ToolTip = "Keeps all conflicting mods enabled at the same time.";

            var btnCancel = MakeBtn("Cancel", Panel2, Fg, () =>
            {
                Decision = ConflictWarningDecision.Cancel;
                DialogResult = false;
                Close();
            });
            btnCancel.IsCancel = true;

            btnRow.Children.Add(btnSwap);
            btnRow.Children.Add(btnAnyway);
            btnRow.Children.Add(btnCancel);
            root.Children.Add(btnRow);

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
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(8, 0, 0, 0),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            b.Click += (s, e) => onClick();
            return b;
        }

        public static ConflictWarningDecision Prompt(Window owner, ConflictWarningContext ctx)
        {
            if (DecisionHookForTest != null) return DecisionHookForTest(ctx);
            var dlg = new ConflictWarningDialog(owner, ctx);
            dlg.ShowDialog();
            return dlg.Decision;
        }
    }

    // v2.1.16 (Eric): Stage Mod Manager and Sounds Mod Manager (Music + Sound Effects) toggle through
    // WorkspaceStateV217.Toggle, not the main list toggle. This pre-Enable check gives them the same Conflict warning popup.
    public static class ManagerConflictEnableV2116
    {
        public static int PromptsForTest = 0;
        public static ConflictWarningContext LastContextForTest = null;

        // Returns true when the enable should proceed. disableOthers lists conflicting enabled mods to disable first.
        public static bool ConfirmEnable(Window owner, string root, string modPath, string modName, List<string> disableOthers)
        {
            try
            {
                if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(modName) || !Directory.Exists(root)) return true;
                var fs = new LocalSdFs(root);
                string folder = modName;
                try
                {
                    string parent = Path.GetFileName(Path.GetDirectoryName((modPath ?? "").TrimEnd('\\', '/')) ?? "");
                    if (string.Equals(parent, "disabled_mods", StringComparison.OrdinalIgnoreCase)) folder = Path.GetFileName(modPath.TrimEnd('\\', '/'));
                }
                catch { }
                string rel = "ultimate/mods/" + folder;
                if (!Directory.Exists(Path.Combine(root, "ultimate", "mods", folder)) && Directory.Exists(Path.Combine(root, "ultimate", "disabled_mods", folder)))
                    rel = "ultimate/disabled_mods/" + folder;
                var files = ModConflictDetector.ScanSingleMod(fs, rel, CancellationToken.None);
                var check = ModConflictDetector.CheckIncomingAgainstEnabled(folder, files, fs, false, null, CancellationToken.None);
                if (check == null || check.Cancelled || !check.HasConflicts) return true;
                var ctx = new ConflictWarningContext { ModName = folder, IsInstall = false, ConflictsByMod = check.ConflictsByMod, AllOverlappingFiles = check.AllOverlappingFiles };
                PromptsForTest++;
                LastContextForTest = ctx;
                var decision = ConflictWarningDialog.Prompt(owner, ctx);
                if (decision == ConflictWarningDecision.Cancel) return false;
                if (decision == ConflictWarningDecision.DisableConflictingAndProceed && disableOthers != null)
                    disableOthers.AddRange(check.ConflictsByMod.Keys);
                return true;
            }
            catch { return true; }
        }
    }

    // Compact non-blocking progress dialog used when pre-Enable / pre-Install needs to scan enabled mods on a cold cache.
    public class ConflictScanProgressDialog : Window
    {
        readonly ProgressBar bar;
        readonly TextBlock statusText;
        readonly CancellationTokenSource cts = new CancellationTokenSource();

        public IncomingConflictCheckResult Result { get; private set; }
        public Exception Error { get; private set; }
        public bool WasCancelled { get { return cts.IsCancellationRequested || (Result != null && Result.Cancelled); } }

        public ConflictScanProgressDialog(
            Window owner,
            string title,
            Func<Action<ConflictProgress>, CancellationToken, IncomingConflictCheckResult> work)
        {
            Title = title;
            Width = 460;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen; UiThemeV1423.ApplyToWindow(this);
            if (owner != null) Owner = owner;
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1F));
            Foreground = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock
            {
                Text = "Checking enabled mods for file conflicts…",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            });

            bar = new ProgressBar { Height = 10, Minimum = 0, Maximum = 1, Value = 0, IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 8) };
            root.Children.Add(bar);

            statusText = new TextBlock
            {
                Text = "Listing /ultimate/mods/…",
                Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2)),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 12)
            };
            root.Children.Add(statusText);

            var cancelBtn = new Button
            {
                Content = "Cancel",
                HorizontalAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(14, 5, 14, 5),
                Background = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3C)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4)),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            cancelBtn.Click += (s, e) =>
            {
                cancelBtn.IsEnabled = false;
                statusText.Text = "Cancelling…";
                try { cts.Cancel(); } catch { }
            };
            root.Children.Add(cancelBtn);
            Content = root;

            Closing += (s, e) => { try { cts.Cancel(); } catch { } };

            Loaded += (s, e) =>
            {
                Task.Run(() =>
                {
                    try
                    {
                        Result = work(p =>
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                bar.IsIndeterminate = p.TotalMods <= 0;
                                if (p.TotalMods > 0)
                                {
                                    bar.Maximum = p.TotalMods;
                                    bar.Value = Math.Min(p.ScannedMods, p.TotalMods);
                                    statusText.Text = "Scanning " + p.ScannedMods + " / " + p.TotalMods + ": " + p.CurrentMod + "…";
                                }
                            }));
                        }, cts.Token);
                    }
                    catch (Exception ex) { Error = ex; }
                    Dispatcher.BeginInvoke(new Action(() => { try { Close(); } catch { } }));
                });
            };
        }
    }
}
