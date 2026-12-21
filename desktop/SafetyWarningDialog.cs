// v1.4.15: Pre-update Wi-Fi / Online Safety Warning dialog with 3 clear choices:
// Install Disabled (Offline), Install Normally, or Cancel.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public class SafetyWarningDialog : Window
    {
        // Unit/self-test hook: when set, bypasses the modal dialog and returns the hook's decision.
        public static Func<SafetyWarningContext, SafetyUpdateDecision> DecisionHookForTest = null;

        public SafetyUpdateDecision Decision { get; private set; }

        static readonly Brush Bg      = new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1F));
        static readonly Brush Panel   = new SolidColorBrush(Color.FromRgb(0x1D, 0x22, 0x2E));
        static readonly Brush Panel2  = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3C));
        static readonly Brush Fg      = new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));
        static readonly Brush Muted   = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Amber   = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        static readonly Brush Red     = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
        static readonly Brush Green   = new SolidColorBrush(Color.FromRgb(0x1F, 0x7A, 0x4C));
        static readonly Brush Accent  = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));

        public SafetyWarningDialog(Window owner, SafetyWarningContext ctx)
        {
            Decision = SafetyUpdateDecision.Cancel;
            Title = ctx.IsSmash ? "Wi-Fi Safety Warning — " + ctx.ItemName : "Online Risk Warning — " + ctx.ItemName;
            Width = 560;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 600;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen; UiThemeV1423.ApplyToWindow(this);
            if (owner != null) Owner = owner;
            Background = Bg;
            Foreground = Fg;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };

            var header = new TextBlock
            {
                Text = ctx.IsSmash ? "Wi-Fi Safety Warning" : "Online Risk Warning",
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Red,
                Margin = new Thickness(0, 0, 0, 6)
            };
            root.Children.Add(header);

            var sub = new TextBlock
            {
                Text = ctx.ItemName + (string.IsNullOrEmpty(ctx.Summary) ? "" : " — " + ctx.Summary),
                FontSize = 13,
                Foreground = Fg,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(sub);

            // Before -> Incoming status card
            var card = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
            var cardStack = new StackPanel();
            string beforeTxt = ctx.Before != null ? ctx.Before.Label : "Unknown";
            string inTxt = ctx.Incoming != null ? ctx.Incoming.Label : "Unknown";
            cardStack.Children.Add(new TextBlock
            {
                Text = "Current: " + beforeTxt + "   →   Incoming Update: " + inTxt,
                FontWeight = FontWeights.SemiBold,
                Foreground = Amber,
                Margin = new Thickness(0, 0, 0, 4)
            });
            if (ctx.Incoming != null && !string.IsNullOrEmpty(ctx.Incoming.Reason))
            {
                cardStack.Children.Add(new TextBlock
                {
                    Text = ctx.Incoming.Reason,
                    Foreground = Muted,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12
                });
            }
            card.Child = cardStack;
            root.Children.Add(card);

            // Risky files list (if any)
            if (ctx.RiskyFiles != null && ctx.RiskyFiles.Count > 0)
            {
                root.Children.Add(new TextBlock
                {
                    Text = "Flagged files detected in incoming update (" + ctx.RiskyFiles.Count + "):",
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Fg,
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 0, 4)
                });
                var listBox = new TextBox
                {
                    IsReadOnly = true,
                    Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x14)),
                    Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.5,
                    BorderThickness = new Thickness(0),
                    MaxHeight = 130,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Text = string.Join(Environment.NewLine, ctx.RiskyFiles.Take(40).ToArray()) + (ctx.RiskyFiles.Count > 40 ? Environment.NewLine + "… (+" + (ctx.RiskyFiles.Count - 40) + " more)" : "")
                };
                root.Children.Add(new Border { Child = listBox, CornerRadius = new CornerRadius(6), Padding = new Thickness(6), Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x14)), Margin = new Thickness(0, 0, 0, 10) });
            }

            string hint = string.IsNullOrEmpty(ctx.DisabledTargetHint) ? "disabled/" : ctx.DisabledTargetHint;
            root.Children.Add(new TextBlock
            {
                Text = "Choosing \"Install Disabled (Offline)\" stages this update into " + hint + " so it will not load online until you manually enable it.",
                Foreground = Muted,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            });

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            if (ctx.CanInstallDisabled)
            {
                var disBtn = MakeBtn("Install Disabled (Offline)", Green, (s, e) => { Decision = SafetyUpdateDecision.InstallDisabled; DialogResult = true; Close(); });
                btnRow.Children.Add(disBtn);
            }
            var normBtn = MakeBtn("Install Normally", Panel2, (s, e) => { Decision = SafetyUpdateDecision.InstallNormally; DialogResult = true; Close(); });
            var cancelBtn = MakeBtn("Cancel", Panel2, (s, e) => { Decision = SafetyUpdateDecision.Cancel; DialogResult = false; Close(); });
            btnRow.Children.Add(normBtn);
            btnRow.Children.Add(cancelBtn);

            root.Children.Add(btnRow);
            Content = root;
        }

        Button MakeBtn(string text, Brush bg, RoutedEventHandler onClick)
        {
            var b = new Button
            {
                Content = text,
                Background = bg,
                Foreground = Fg,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(8, 0, 0, 0),
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            b.Click += onClick;
            return b;
        }

        public static SafetyUpdateDecision Prompt(Window owner, SafetyWarningContext ctx)
        {
            if (DecisionHookForTest != null) return DecisionHookForTest(ctx);
            if (owner != null && !owner.Dispatcher.CheckAccess())
            {
                return (SafetyUpdateDecision)owner.Dispatcher.Invoke(new Func<SafetyUpdateDecision>(() => Prompt(owner, ctx)));
            }
            var dlg = new SafetyWarningDialog(owner, ctx);
            dlg.ShowDialog();
            return dlg.Decision;
        }
    }
}
