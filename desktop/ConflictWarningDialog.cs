// v1.4.16: Pre-Enable & Pre-Install Mod Conflict Warning dialog + non-blocking scan progress dialog.
using System;
using System.Collections.Generic;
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

        static readonly Brush Bg      = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1F));
        static readonly Brush Panel   = new SolidColorBrush(Color.FromRgb(0x1D, 0x22, 0x2E));
        static readonly Brush Panel2  = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3C));
        static readonly Brush Fg      = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));
        static readonly Brush Muted   = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Amber   = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        static readonly Brush Accent  = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Green   = new SolidColorBrush(Color.FromRgb(0x1F, 0x7A, 0x4C));

        public ConflictWarningDialog(Window owner, ConflictWarningContext ctx)
        {
            Decision = ConflictWarningDecision.Cancel;
            string verb = ctx.IsInstall ? "Install" : "Enable";
            Title = "Mod Conflict Warning — " + ctx.ModName;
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
                Text = "Mod Conflict Warning",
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

            var sb = new StringBuilder();
            if (ctx.ConflictsByMod != null)
            {
                foreach (var kv in ctx.ConflictsByMod.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    sb.AppendLine("[CONFLICTS WITH] " + kv.Key + " (" + kv.Value.Count + " file(s)):");
                    foreach (var f in kv.Value)
                        sb.AppendLine("  - " + f);
                    sb.AppendLine();
                }
            }

            var detailBox = new TextBox
            {
                IsReadOnly = true,
                Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x14)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                BorderThickness = new Thickness(0),
                Height = 200,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(8),
                Text = sb.ToString().TrimEnd(),
                Margin = new Thickness(0, 0, 0, 14)
            };
            root.Children.Add(detailBox);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            var btnSwap = MakeBtn(verb + " & Disable Conflicting Mod(s)", Green, Brushes.White, () =>
            {
                Decision = ConflictWarningDecision.DisableConflictingAndProceed;
                DialogResult = true;
                Close();
            });
            btnSwap.ToolTip = "Moves the conflicting enabled mod(s) to ultimate/disabled_mods/ and proceeds.";

            var btnAnyway = MakeBtn(verb + " Anyway", Panel2, Amber, () =>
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
