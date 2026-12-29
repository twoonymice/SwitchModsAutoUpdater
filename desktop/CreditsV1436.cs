// v1.4.36: "Credits" button directly to the left of "Support Me" in the top row of the top-right header stack on both the
// Switch Mods and Smash Mods pages, plus the dark-glass "Credits — Switch Mods Auto-Updater" dialog listing MoonyTwice and the
// upstream Switch CFW / sysmodule / overlay and Super Smash Bros. Ultimate modding projects. Every link is opened through
// BrowserLinks.Open (so self-tests capture the URL via BrowserLinks.OpenHookForTest instead of launching a browser).
// "Discord: MoonySB" copies the Discord handle to the clipboard. Credits is read-only and stays enabled in every busy state.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public const string CreditsButtonTextV1436 = "Credits";
        Button creditsBtnV1436;
        CreditsDialogV1436 creditsDialogV1436;
        int creditsOpenCountV1436;

        public Button CreditsButtonForTestV1436 { get { return creditsBtnV1436; } }
        public CreditsDialogV1436 CreditsDialogForTestV1436 { get { return creditsDialogV1436; } }
        public int CreditsOpenCountForTestV1436 { get { return creditsOpenCountV1436; } }
        public FrameworkElement HeaderTopRowForTestV1436 { get { return creditsBtnV1436 != null ? VisualTreeHelper.GetParent(creditsBtnV1436) as FrameworkElement : null; } }

        Button BuildCreditsButtonV1436()
        {
            var normalBg = new SolidColorBrush(Color.FromArgb(0xC8, 0x16, 0x1C, 0x2C));
            var hoverBg = new SolidColorBrush(Color.FromArgb(0xE6, 0x2A, 0x34, 0x52));
            var borderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0x8C, 0x9C, 0xC4));

            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = CreditsButtonTextV1436,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center
            });

            var b = new Button
            {
                Tag = "CreditsV1436",
                Content = sp,
                Background = normalBg,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                ToolTip = "Credits — who built Switch Mods Auto-Updater and the upstream projects it builds on"
            };
            b.Template = MakeRoundedButtonTemplateV1428(6);
            b.MouseEnter += (s, e) => { if (b.IsEnabled) b.Background = hoverBg; };
            b.MouseLeave += (s, e) => { if (b.IsEnabled) b.Background = normalBg; };
            b.Click += (s, e) => OpenCreditsDialogV1436();
            buttons.Add(b);   // v1.4.36: managed by the busy-state logic, which always keeps it enabled (read-only)
            creditsBtnV1436 = b;
            return b;
        }

        public CreditsDialogV1436 OpenCreditsDialogV1436()
        {
            creditsOpenCountV1436++;
            if (creditsDialogV1436 != null && creditsDialogV1436.IsVisible)
            {
                try { creditsDialogV1436.Activate(); } catch { }
                return creditsDialogV1436;
            }
            var dlg = new CreditsDialogV1436(this);
            creditsDialogV1436 = dlg;
            dlg.Closed += (s, e) => { if (ReferenceEquals(creditsDialogV1436, dlg)) creditsDialogV1436 = null; };
            if (isTestMode) dlg.Show(); else dlg.ShowDialog();
            return dlg;
        }
    }

    public class CreditsEntryV1436
    {
        public string Name;
        public string Author;
        public string Url;
        public string LinkLabel;
    }

    public class CreditsDialogV1436 : Window
    {
        public const string DialogTitleV1436 = "Credits — Switch Mods Auto-Updater";
        public const string DiscordHandleV1436 = "MoonySB";

        // v2.1.5: concise non-affiliation disclaimer shown softly at the bottom of the Credits dialog (Hardware Mode and Emulator Mode).
        public const string DisclaimerTextV215 =
            "Switch Mods Auto-Updater is an independent, community-made open-source tool and is not affiliated with, endorsed by, or sponsored by Nintendo, Bandai Namco, Sora Ltd., or any emulator, mod, or homebrew team (including Atmosphère, Hekate, ARCropolis, GameBanana, Nextendo, Ryujinx, Citron, Eden, Yuzu, or Sudachi). All trademarks belong to their respective owners; this project distributes no copyrighted game files, console keys, or Nintendo firmware.";
        TextBlock disclaimerV215;
        public TextBlock DisclaimerForTestV215 { get { return disclaimerV215; } }

        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x12, 0x15, 0x1C));
        static readonly Brush CardBg = new SolidColorBrush(Color.FromArgb(0xB4, 0x1B, 0x21, 0x30));
        static readonly Brush CardBorder = new SolidColorBrush(Color.FromArgb(0x90, 0x3C, 0x47, 0x64));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xF1, 0xF4, 0xFA));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0xA3, 0xAB, 0xBE));
        static readonly Brush LinkBrush = new SolidColorBrush(Color.FromRgb(0x7F, 0xB3, 0xFF));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x9D, 0xB4, 0xFF));

        public static readonly CreditsEntryV1436[] SwitchCreditsV1436 = new[]
        {
            E("Atmosphère", "Atmosphere-NX", "https://github.com/Atmosphere-NX/Atmosphere"),
            E("Hekate", "CTCaer", "https://github.com/CTCaer/hekate"),
            E("Ultrahand Overlay", "ppkantorski", "https://github.com/ppkantorski/Ultrahand-Overlay"),
            E("nx-ovlloader", "ppkantorski", "https://github.com/ppkantorski/nx-ovlloader"),
            E("ftpsrv", "ITotalJustice", "https://github.com/ITotalJustice/ftpsrv"),
            E("sys-patch", "impeeza", "https://github.com/impeeza/sys-patch"),
            E("Horizon-OC", "Horizon-OC", "https://github.com/Horizon-OC/Horizon-OC"),
            E("SwitchUpdater.ovl & Switch Updater HUD", "MoonyTwice", "https://github.com/twoonymice/SwitchUpdaterOverlay"),
            E("SharpCompress (MIT)", "adamhathcock — embedded offline archive extraction", "https://github.com/adamhathcock/sharpcompress"),
        };

        public static readonly CreditsEntryV1436[] SmashCreditsV1436 = new[]
        {
            E("ARCropolis", "Raytwo", "https://github.com/Raytwo/ARCropolis"),
            E("Skyline", "skyline-dev", "https://github.com/skyline-dev/skyline"),
            E("Smashline", "blujay-dev", "https://github.com/HDR-Development/smashline"),
            E("GameBanana", "", "https://gamebanana.com"),
            E("Training Modpack", "jugeeya", "https://github.com/jugeeya/UltimateTrainingModpack"),
            E("SSBU Online Deluxe", "saad-script", "https://github.com/saad-script/ssbu-online-deluxe"),
            E("Ultimate Latency", "", "https://github.com/saad-script/ssbu-online-deluxe"),
            E("MoonyDetect", "MoonyTwice — inspired by SableDetect by nerf_0", "https://github.com/twoonymice/MoonyDetect"),
        };

        public static readonly CreditsEntryV1436[] RcmCreditsV150 = new[]
        {
            E("TegraRcmSmash / fusée-gelée (GPL-3.0)", "rajkosto / reswitched — RCM intermezzo stub", "https://github.com/rajkosto/TegraRcmSmash"),
            E("libwdi / wdi-simple (LGPL-3.0)", "Pete Batard — one-click APX libusbK and USB Bridge WinUSB driver installer", "https://github.com/pbatard/libwdi"),
            E("shofel2 RCM jig photo", "fail0verflow — RCM jig reference photo", "https://github.com/fail0verflow/shofel2/tree/master/rcm-jig"),
        };

        public static readonly CreditsEntryV1436[] AudioCreditsV223 = new[]
        {
            E("NVorbis 0.8.6 (MIT)", "Andrew Ward and contributors - built-in OGG Vorbis decoder", "https://github.com/NVorbis/NVorbis"),
            E("Concentus 2.2.3 (BSD-3-Clause)", "Logan Stromberg and the Opus/Skype/Xiph.Org authors - built-in Opus encoder and decoder", "https://github.com/lostromb/concentus"),
        };

        static CreditsEntryV1436 E(string n, string a, string u) { return new CreditsEntryV1436 { Name = n, Author = a, Url = u }; }

        readonly List<string> openedUrls = new List<string>();
        readonly List<Hyperlink> links = new List<Hyperlink>();
        readonly List<string> linkUrls = new List<string>();
        Button closeBtn;
        Hyperlink discordLink;
        TextBlock discordCopied;
        int discordCopyCount;
        string lastDiscordCopy = "";

        public List<string> OpenedUrlsForTest { get { return openedUrls; } }
        public List<Hyperlink> LinksForTest { get { return links; } }
        public List<string> LinkUrlsForTest { get { return linkUrls; } }
        public Button CloseButtonForTest { get { return closeBtn; } }
        public Hyperlink DiscordLinkForTest { get { return discordLink; } }
        public int DiscordCopyCountForTest { get { return discordCopyCount; } }
        public string LastDiscordCopyForTest { get { return lastDiscordCopy; } }
        public ScrollViewer ScrollForTest { get; private set; }

        public CreditsDialogV1436(Window owner)
        {
            Title = DialogTitleV1436;
            Width = 620; Height = 640;
            MinWidth = 460; MinHeight = 360;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;

            var root = new DockPanel { Margin = new Thickness(18, 16, 18, 14), LastChildFill = true };

            var header = new StackPanel { Margin = new Thickness(2, 0, 0, 10) };
            header.Children.Add(new TextBlock { Text = "Credits", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Fg });
            header.Children.Add(new TextBlock { Text = "Switch Mods Auto-Updater v" + RemoteSources.AppVersion + " — thank you to everyone whose work makes this possible.", Foreground = Muted, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            closeBtn = new Button
            {
                Content = "Close", Tag = "CreditsCloseV1436", IsCancel = true, IsDefault = true,
                Padding = new Thickness(18, 5, 18, 5), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33)), Foreground = Fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x5C)), BorderThickness = new Thickness(1)
            };
            closeBtn.Click += (s, e) => Close();
            bottom.Children.Add(closeBtn);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            var content = new StackPanel();
            content.Children.Add(BuildCreatorCard());
            content.Children.Add(BuildSection("Switch CFW, Sysmodules & Overlays", SwitchCreditsV1436));
            content.Children.Add(BuildSection("Super Smash Bros. Ultimate Modding & Ecosystem", SmashCreditsV1436));
            content.Children.Add(BuildSection("RCM Payload Injection & Driver (Start from Unmodded)", RcmCreditsV150));
            content.Children.Add(BuildSection("Audio libraries (Sounds Manager editing)", AudioCreditsV223));   // v2.2.3
            content.Children.Add(BuildDisclaimerV215());   // v2.1.5: non-affiliation disclaimer at the bottom of the Credits dialog

            ScrollForTest = new ScrollViewer
            {
                Content = content,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Tag = "CreditsScrollV1436"
            };
            root.Children.Add(ScrollForTest);
            Content = root;

            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
            Loaded += (s, e) => { try { closeBtn.Focus(); } catch { } };
        }

        // v2.1.5: small, muted disclaimer text under the credit cards; no card or border so the dialog stays uncluttered.
        FrameworkElement BuildDisclaimerV215()
        {
            var box = new Border
            {
                Tag = "CreditsDisclaimerV215",
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0x3C, 0x47, 0x64)),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(4, 8, 8, 2),
                Margin = new Thickness(0, 2, 6, 4)
            };
            disclaimerV215 = new TextBlock
            {
                Text = DisclaimerTextV215,
                Tag = "CreditsDisclaimerTextV215",
                FontSize = 11,
                FontStyle = FontStyles.Italic,
                Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0x87, 0x9C)),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 15
            };
            box.Child = disclaimerV215;
            return box;
        }

        Border Card()
        {
            return new Border
            {
                Background = CardBg, BorderBrush = CardBorder, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 6, 10)
            };
        }

        Border BuildCreatorCard()
        {
            var card = Card();
            card.Tag = "CreditsCreatorV1436";
            var sp = new StackPanel();
            var line = new TextBlock { FontSize = 14, Foreground = Fg, TextWrapping = TextWrapping.Wrap };
            line.Inlines.Add(new Run("Created by: ") { Foreground = Muted });
            line.Inlines.Add(new Run("MoonyTwice") { FontWeight = FontWeights.Bold, Foreground = Fg });
            sp.Children.Add(line);

            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            row.Children.Add(LinkChip("GitHub: twoonymice", "https://github.com/twoonymice"));
            row.Children.Add(LinkChip("Ko-fi: moonytwice", "https://ko-fi.com/moonytwice"));

            var dText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            discordLink = MakeLink("Discord: MoonySB", null);
            discordLink.ToolTip = "Copy the Discord handle MoonySB";
            discordLink.Click += (s, e) => CopyDiscord();
            dText.Inlines.Add(discordLink);
            discordCopied = new TextBlock { Text = "", Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 };
            var dRow = new StackPanel { Orientation = Orientation.Horizontal };
            dRow.Children.Add(dText); dRow.Children.Add(discordCopied);
            row.Children.Add(Chip(dRow));
            sp.Children.Add(row);
            card.Child = sp;
            return card;
        }

        void CopyDiscord()
        {
            bool ok = false;
            try { Clipboard.SetDataObject(DiscordHandleV1436, true); ok = true; } catch { }
            discordCopyCount++;
            lastDiscordCopy = ok ? DiscordHandleV1436 : "";
            if (discordCopied != null) discordCopied.Text = ok ? "Copied!" : "Copy failed";
        }

        Border Chip(UIElement child)
        {
            return new Border
            {
                Child = child,
                Background = new SolidColorBrush(Color.FromArgb(0x80, 0x24, 0x2C, 0x42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x4A, 0x58, 0x80)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(0, 0, 8, 4)
            };
        }

        Border LinkChip(string text, string url)
        {
            var tb = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            tb.Inlines.Add(MakeLink(text, url));
            return Chip(tb);
        }

        Hyperlink MakeLink(string text, string url)
        {
            var h = new Hyperlink(new Run(text)) { Foreground = LinkBrush, Cursor = Cursors.Hand, TextDecorations = null };
            links.Add(h);
            linkUrls.Add(url ?? "");
            if (url != null)
            {
                h.ToolTip = url;
                h.Click += (s, e) => OpenUrl(url);
            }
            return h;
        }

        public bool OpenUrl(string url)
        {
            openedUrls.Add(url ?? "");
            return BrowserLinks.Open(url);
        }

        Border BuildSection(string title, CreditsEntryV1436[] entries)
        {
            var card = Card();
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = Accent, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
            foreach (var en in entries)
            {
                var tb = new TextBlock { Foreground = Fg, Margin = new Thickness(2, 2, 0, 2), TextWrapping = TextWrapping.Wrap, Tag = "CreditsEntryV1436" };
                tb.Inlines.Add(new Run("•  ") { Foreground = Muted });
                tb.Inlines.Add(MakeLink(en.Name, en.Url));
                if (!string.IsNullOrEmpty(en.Author)) tb.Inlines.Add(new Run("  (" + en.Author + ")") { Foreground = Muted });
                sp.Children.Add(tb);
            }
            card.Child = sp;
            return card;
        }
    }
}
