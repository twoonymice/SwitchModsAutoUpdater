// v1.9.0 (Eric): Active Profile dropdown + New Profile in the header, profile switching with a
// Push Profile to Switch confirmation, and per-page profile indicators.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    static class ProfileUiV190
    {
        public static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x16, 0x1A, 0x24));
        public static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1E, 0x24, 0x33));
        public static readonly Brush Edge = new SolidColorBrush(Color.FromRgb(0x32, 0x3D, 0x54));
        public static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
        public static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xC2));
        public static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x6C, 0xA8, 0xFF));
        public static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(0xF2, 0xB8, 0x4B));
        public static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0x6F, 0xD0, 0x8C));
        public static readonly Brush Bad = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8A));

        public static void Frame(Window w, Window owner, string title, double width)
        {
            w.Title = title;
            if (owner != null && owner.IsVisible) w.Owner = owner;
            w.WindowStartupLocation = w.Owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            w.Width = width;
            w.ShowInTaskbar = false;
            w.Background = Bg; w.Foreground = Fg;
            w.FontFamily = new FontFamily("Segoe UI"); w.FontSize = 13;
            UiThemeV1423.ApplyToWindow(w);
            SelfTestWindowGuardV1423.Apply(w);
        }

        public static Button Btn(string label, bool primary, RoutedEventHandler click)
        {
            var b = new Button
            {
                Content = label, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 6, 14, 6),
                Foreground = Brushes.White, Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(primary ? Color.FromRgb(0x2B, 0x5D, 0xB8) : Color.FromRgb(0x27, 0x2D, 0x3A)),
                BorderBrush = new SolidColorBrush(primary ? Color.FromRgb(0x4C, 0x8D, 0xFF) : Color.FromRgb(0x3D, 0x47, 0x5C)),
                BorderThickness = new Thickness(1)
            };
            b.Click += click;
            return b;
        }

        public static void Finish(Window w, bool ok) { try { w.DialogResult = ok; } catch { w.Close(); } }
    }

    public class ProfileNameDialogV190 : Window
    {
        public string Result = null;
        public readonly TextBox NameBox;
        public readonly TextBlock ErrorText;
        readonly Func<string, string> validate;

        public ProfileNameDialogV190(Window owner, string title, string intro, string initial, string okLabel, Func<string, string> validator)
        {
            validate = validator;
            ProfileUiV190.Frame(this, owner, title, 440);
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            var root = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            root.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = ProfileUiV190.Fg, Margin = new Thickness(0, 0, 0, 8) });
            root.Children.Add(new TextBlock { Text = intro, Foreground = ProfileUiV190.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            root.Children.Add(new TextBlock { Text = "Profile name", Foreground = ProfileUiV190.Muted, Margin = new Thickness(0, 0, 0, 4) });
            NameBox = new TextBox
            {
                Text = initial ?? "", Height = 28, FontSize = 13, Padding = new Thickness(6, 3, 6, 3), MaxLength = ProfileStoreV190.MaxNameLength,
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x33)), Foreground = ProfileUiV190.Fg, CaretBrush = ProfileUiV190.Fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x5C)), BorderThickness = new Thickness(1)
            };
            root.Children.Add(NameBox);
            ErrorText = new TextBlock { Text = "", Foreground = ProfileUiV190.Bad, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), MinHeight = 16 };
            root.Children.Add(ErrorText);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = ProfileUiV190.Btn("Cancel", false, (s, e) => { Result = null; ProfileUiV190.Finish(this, false); });
            cancel.IsCancel = true;
            var ok = ProfileUiV190.Btn(okLabel, true, (s, e) => { if (TryAccept()) ProfileUiV190.Finish(this, true); });
            ok.IsDefault = true;
            btns.Children.Add(cancel); btns.Children.Add(ok);
            root.Children.Add(btns);
            Content = root;
            Loaded += (s, e) => { NameBox.Focus(); NameBox.SelectAll(); };
        }

        public bool TryAccept()
        {
            string err = validate(NameBox.Text);
            ErrorText.Text = err ?? "";
            if (err != null) return false;
            Result = NameBox.Text.Trim();
            return true;
        }
    }

    public class PushProfileDialogV190 : Window
    {
        public const string PushLabel = "Push Profile to Switch";
        public bool Confirmed = false;
        public readonly ProfileDiffV190 Diff;
        public readonly bool Connected;
        public readonly Button PushButton, CancelButton;
        public readonly List<string> ChangeLines;
        public readonly string Notice;

        public PushProfileDialogV190(Window owner, ProfileDiffV190 diff, bool connected, string blocked)
        {
            Diff = diff; Connected = connected;
            ProfileUiV190.Frame(this, owner, EmulatorModeV200.Words("Push Profile to Switch"), 720);
            Height = Math.Min(560, Math.Max(360, SystemParameters.WorkArea.Height * 0.85));
            MinWidth = 520; MinHeight = 340;
            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = EmulatorModeV200.Words("Push Profile to Switch"), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = ProfileUiV190.Fg });
            head.Children.Add(new TextBlock
            {
                Text = EmulatorModeV200.On ? "Switching from " + diff.From + " to " + diff.To + " changes what is enabled in your emulator. Review the changes below, then apply them." : "Switching from " + diff.From + " to " + diff.To + " changes what is enabled on your Switch. Review the changes below, then push them.",
                TextWrapping = TextWrapping.Wrap, Foreground = ProfileUiV190.Muted, Margin = new Thickness(0, 6, 0, 8)
            });
            bool canPush = connected && string.IsNullOrEmpty(blocked);
            Notice = EmulatorModeV200.Words(!connected ? "No Switch SD card or Wi-Fi FTP connection was found. Connect your Switch or plug in the SD card to push this profile. You can review the changes here."
                : !string.IsNullOrEmpty(blocked) ? blocked
                : diff.Count == 0 ? "No changes needed: " + diff.To + " already matches what is on your Switch."
                : diff.Count + " change" + (diff.Count == 1 ? "" : "s") + " will be pushed to your Switch.");
            head.Children.Add(new TextBlock { Text = Notice, Foreground = canPush ? ProfileUiV190.Accent : ProfileUiV190.Warn, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            var warnings = new List<string>();
            foreach (var c in diff.PluginChanges.Where(c => !c.Enable))
            {
                string n = (c.Item.Name + " " + c.Item.Path).ToLowerInvariant();
                if (n.Contains("ftpsrv") || n.Contains("420000000000011b")) warnings.Add("Disabling ftpsrv turns off Wi-Fi FTP after the next reboot.");
                else if (n.Contains("nx-ovlloader") || n.Contains("420000000007e51a")) warnings.Add("Disabling nx-ovlloader turns off overlays after the next reboot.");
                else if (n.Contains("horizon-oc") || n.Contains("horizon oc")) warnings.Add("Horizon-OC will be disabled.");
            }
            if (diff.PluginChanges.Any(c => c.Item.Kind == "Sysmodule" || c.Item.Kind == "Overlay")) warnings.Add("Sysmodule and overlay changes take effect after rebooting the Switch.");
            if (diff.Untouched > 0) warnings.Add(diff.Untouched + " item(s) added after " + diff.To + " was saved stay as they are.");
            if (warnings.Count > 0)
                head.Children.Add(new Border
                {
                    Background = ProfileUiV190.Panel, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8),
                    Child = new TextBlock { Text = string.Join("\n", warnings.ToArray()), Foreground = ProfileUiV190.Warn, TextWrapping = TextWrapping.Wrap }
                });
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            PushButton = ProfileUiV190.Btn(EmulatorModeV200.Words(PushLabel), true, (s, e) => { Confirmed = true; ProfileUiV190.Finish(this, true); });
            PushButton.IsEnabled = canPush;
            if (!canPush) PushButton.Opacity = 0.45;
            CancelButton = ProfileUiV190.Btn("Cancel", false, (s, e) => { Confirmed = false; ProfileUiV190.Finish(this, false); });
            CancelButton.IsCancel = true;
            btns.Children.Add(PushButton); btns.Children.Add(CancelButton);
            DockPanel.SetDock(btns, Dock.Bottom); root.Children.Add(btns);

            ChangeLines = diff.Lines();
            var list = new StackPanel();
            Action<string> section = t => list.Children.Add(new TextBlock { Text = t, Foreground = ProfileUiV190.Fg, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 4) });
            Action<string, Brush> line = (t, b) => list.Children.Add(new TextBlock { Text = t, Foreground = b, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 2, 0, 2) });
            if (diff.WorkspaceChanges) { section("ARCropolis workspace"); line(ChangeLines[0], ProfileUiV190.Accent); }
            var pc = diff.PluginChanges;
            if (pc.Count > 0) { section("Plugins (" + pc.Count + ")"); foreach (var c in pc) line(c.Text, c.Enable ? ProfileUiV190.Good : ProfileUiV190.Bad); }
            var cc = diff.CosmeticChanges;
            if (cc.Count > 0) { section("Cosmetic mods (" + cc.Count + ")"); foreach (var c in cc) line(c.Text, c.Enable ? ProfileUiV190.Good : ProfileUiV190.Bad); }
            if (diff.Count == 0) line("Nothing to change.", ProfileUiV190.Muted);
            root.Children.Add(new Border
            {
                Background = ProfileUiV190.Panel, BorderBrush = ProfileUiV190.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 4, 10, 8),
                Child = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            });
            Content = root;
        }
    }

    public partial class MainWindow
    {
        ProfileStoreV190 profilesV190;
        Border profilePanelV190;
        DockPanel profileRowV190;
        TextBlock profileLabelV190, profilePageTextV190;
        ComboBox profileBoxV190;
        Button newProfileBtnV190, manageProfileBtnV190;
        bool profileFillingV190, profileSwitchingV190, profileSyncQueuedV190;
        object arcTipBaseV190;

        public static Func<PushProfileDialogV190, bool> PushProfileHookForTestV190 = null;
        public static Func<ProfileNameDialogV190, string> ProfileNameHookForTestV190 = null;
        public ProfileApplyResultV190 LastProfileApplyForTestV190 = null;
        public ProfileStoreV190 ProfilesForTestV190 { get { return profilesV190; } }
        public Border ProfilePanelForTestV190 { get { return profilePanelV190; } }
        public TextBlock ProfileLabelForTestV190 { get { return profileLabelV190; } }
        public TextBlock ProfilePageTextForTestV190 { get { return profilePageTextV190; } }
        public ComboBox ProfileBoxForTestV190 { get { return profileBoxV190; } }
        public Button NewProfileButtonForTestV190 { get { return newProfileBtnV190; } }
        public Button ManageProfileButtonForTestV190 { get { return manageProfileBtnV190; } }

        bool ProfileTestModeV190 { get { return isTestMode || Program.SelfTestRunV1422; } }

        Button ProfileHeaderButtonV190(string label, RoutedEventHandler click)
        {
            var b = new Button
            {
                Content = label, Height = 24, FontSize = 11, Padding = new Thickness(9, 1, 9, 1), Margin = new Thickness(4, 0, 0, 0),
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x3A, 0x5A)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x5F, 0x8A)), BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
            };
            b.Click += click;
            return b;
        }

        Border BuildProfilePanelV190()
        {
            profilesV190 = ProfileStoreV190.Load(!ProfileTestModeV190 || ProfileStoreV190.PathOverrideForTest != null);
            profileRowV190 = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
            profileLabelV190 = new TextBlock { Text = "Mod Profile:", Foreground = UtilityPanelV189.Text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            profileBoxV190 = new ComboBox
            {
                Width = 130, Height = 24, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "The profile whose plugins, ARCropolis workspace and cosmetic mods are on your Switch. Pick another profile to push its setup to the Switch."
            };
            ComboThemeV1424.ApplyToCombo(profileBoxV190);
            profileBoxV190.SelectionChanged += (s, e) =>
            {
                if (profileFillingV190) return;
                string pick = profileBoxV190.SelectedItem as string;
                if (pick == null || string.Equals(pick, profilesV190.ActiveName, StringComparison.OrdinalIgnoreCase)) return;
                // Let the dropdown close before the confirmation opens.
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => RequestProfileSwitchV190(pick)));
            };
            newProfileBtnV190 = ProfileHeaderButtonV190("New Profile", (s, e) => OnNewProfileV190());
            newProfileBtnV190.ToolTip = "Create a new profile that starts as a copy of your current setup. Then toggle what should be different.";
            manageProfileBtnV190 = ProfileHeaderButtonV190("Manage", (s, e) => OpenProfileManageMenuV190());
            manageProfileBtnV190.Background = new SolidColorBrush(Color.FromRgb(0x27, 0x2D, 0x3A));
            manageProfileBtnV190.BorderBrush = UtilityPanelV189.Edge;
            manageProfileBtnV190.ToolTip = "Rename or delete a profile. The Main profile is protected.";
            profilePageTextV190 = new TextBlock
            {
                Text = "", Foreground = UtilityPanelV189.Text, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, Tag = "ProfilePageIndicatorV190"
            };
            foreach (UIElement c in new UIElement[] { profileLabelV190, profileBoxV190, newProfileBtnV190, manageProfileBtnV190 })
            {
                DockPanel.SetDock(c, Dock.Left);
                profileRowV190.Children.Add(c);
            }
            profileRowV190.Children.Add(profilePageTextV190);
            profilePanelV190 = UtilityPanelV189.Make(profileRowV190, "ActiveProfilePanelV190");
            profilePanelV190.Padding = new Thickness(8, 2, 8, 2);
            profilePanelV190.Margin = new Thickness(0, 3, 0, 3);
            profilePanelV190.HorizontalAlignment = HorizontalAlignment.Left;
            profilePanelV190.MaxWidth = 640;
            // Never widen the Auto-sized left header column.
            Action cap = () =>
            {
                double w = Math.Max(headerTitleRowV1437 != null ? headerTitleRowV1437.ActualWidth : 0, headerPushRowV1437 != null ? headerPushRowV1437.ActualWidth : 0);
                // v2.0.1: leave room for the Emulator Mode / Hardware Mode toggle to the right of the panel.
                double usedV201 = modeToggleBtnV200 != null ? modeToggleBtnV200.ActualWidth + modeToggleBtnV200.Margin.Left + modeToggleBtnV200.Margin.Right : 0;
                if (w > 0) profilePanelV190.MaxWidth = Math.Max(300, Math.Floor(w - usedV201));
            };
            if (headerTitleRowV1437 != null) headerTitleRowV1437.SizeChanged += (s, e) => cap();
            if (headerPushRowV1437 != null) headerPushRowV1437.SizeChanged += (s, e) => cap();
            FillProfileBoxV190();
            return profilePanelV190;
        }

        // Restores the active profile's ARCropolis workspace selection once the picker exists.
        void InitProfileWorkspaceV190()
        {
            if (profilesV190 == null) return;
            if (arcProfileBoxV1420 != null) arcTipBaseV190 = arcProfileBoxV1420.ToolTip;
            string ws = profilesV190.Active.ArcWorkspace;
            if (ProfileEngineV190.ValidWorkspaceKey(ws)) ArcPresetReader.SelectedChoiceKey = ws;
            UpdateProfileIndicatorV190();
        }

        void FillProfileBoxV190()
        {
            if (profileBoxV190 == null) return;
            profileFillingV190 = true;
            try
            {
                profileBoxV190.Items.Clear();
                foreach (var p in profilesV190.Profiles) profileBoxV190.Items.Add(p.Name);
                profileBoxV190.SelectedItem = profilesV190.Active.Name;
            }
            finally { profileFillingV190 = false; }
            manageProfileBtnV190.Visibility = profilesV190.Profiles.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            UpdateProfileIndicatorV190();
        }

        ArcWorkspaceChoice CurrentWorkspaceChoiceV190()
        {
            var choices = ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>();
            return ArcPresetReader.PickChoice(choices, ArcPresetReader.SelectedChoiceKey);
        }

        // Copies the live card state into a profile snapshot (only for pages that were actually scanned).
        void CaptureIntoV190(ModProfileV190 p)
        {
            bool test = ProfileTestModeV190;
            bool sw = switchRows.Count > 0 && (test || switchScanned);
            bool sm = smashRows.Count > 0 && (test || smashScanned);
            var choice = CurrentWorkspaceChoiceV190();
            if (choice != null && ProfileEngineV190.ValidWorkspaceKey(choice.Key) && (sm || test))
            {
                p.ArcWorkspace = choice.Key;
                p.ArcWorkspaceLabel = ProfileEngineV190.WorkspaceLabel(choice);
            }
            if (sw && EmulatorModeV200.On) { if (!sm) ProfileEngineV190.MergePage(p, switchRows, true, null, true); }   // v2.0.0: the Emulator page lists Smash plugins
            else if (sw) ProfileEngineV190.MergePage(p, switchRows, false, null, false);
            if (sm)
            {
                var arc = ArcPresetToggleV1422.ActiveState();
                bool haveChoices = (ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>()).Count > 0;
                bool keep = false;
                if (arc != null && choice != null && arc.SelectedKey != choice.Key) { arc = null; keep = true; }
                if (arc == null && haveChoices && ArcPresetToggleV1422.Enabled)
                {
                    ArcWorkspaceChoice cached;
                    if (choice != null && ArcPresetCacheV1426.TryGet(choice.Key, out cached) && cached.HasPresetFile && !cached.Legacy)
                    { arc = ArcPresetStateV1426.StateForChoice(cached, null); keep = false; }
                    else if (choice != null && (choice.FromCacheV1422 || (choice.HasPresetFile && !choice.Legacy))) keep = true;
                }
                ProfileEngineV190.MergePage(p, smashRows, true, arc, keep);
            }
        }

        public void SyncActiveProfileV190()
        {
            if (profilesV190 == null || profileSwitchingV190) return;
            try
            {
                if (!ProfileTestModeV190 && (isSwitchDisconnectedV152 || scanLoading || MutatingBusyV1435)) return;
                CaptureIntoV190(profilesV190.Active);
                profilesV190.Save();
            }
            catch { }
            UpdateProfileIndicatorV190();
        }

        DispatcherTimer profileSyncTimerV190;
        void QueueProfileSyncV190()
        {
            if (profilesV190 == null || profileSyncQueuedV190 || profileSwitchingV190) return;
            if (ProfileTestModeV190 && ProfileStoreV190.PathOverrideForTest == null) return;
            profileSyncQueuedV190 = true;
            if (profileSyncTimerV190 == null)
            {
                profileSyncTimerV190 = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(ProfileTestModeV190 ? 1 : 400) };
                profileSyncTimerV190.Tick += (s, e) => { profileSyncTimerV190.Stop(); profileSyncQueuedV190 = false; SyncActiveProfileV190(); };
                Closed += (s, e) => { if (profileSyncQueuedV190) { profileSyncTimerV190.Stop(); profileSyncQueuedV190 = false; SyncActiveProfileV190(); } };
            }
            profileSyncTimerV190.Start();
        }
        public void FlushProfileSyncForTestV190()
        {
            if (profileSyncTimerV190 != null) profileSyncTimerV190.Stop();
            profileSyncQueuedV190 = false;
            SyncActiveProfileV190();
        }

        static string Names(IEnumerable<ProfileItemV190> items, bool enabled)
        {
            var l = items.Where(i => i.Enabled == enabled).Select(i => i.Name).ToList();
            if (l.Count == 0) return "none";
            return string.Join(", ", l.Take(25).ToArray()) + (l.Count > 25 ? " and " + (l.Count - 25) + " more" : "");
        }

        void UpdateProfileIndicatorV190()
        {
            if (profilePageTextV190 == null || profilesV190 == null) return;
            var p = profilesV190.Active;
            if (activePage == AppPage.Smash)
            {
                var sp = p.SmashPlugins;
                string ws = p.WorkspaceName;
                // v2.0.2: the ARCropolis workspace status is no longer repeated here (the ARCropolis dropdown in the utility bar shows it).
                profilePageTextV190.Text = sp.Count(i => i.Enabled) + "/" + sp.Count + " plugins · " + p.CosmeticMods.Count(i => i.Enabled) + "/" + p.CosmeticMods.Count + " mods on";
                profilePageTextV190.ToolTip = p.Name + " profile (Smash)\nARCropolis workspace: " + (ws.Length > 0 ? p.ArcWorkspaceLabel : "none")
                    + "\nPlugins on: " + Names(sp, true) + "\nPlugins off: " + Names(sp, false)
                    + "\nCosmetic mods on: " + p.CosmeticMods.Count(i => i.Enabled) + " of " + p.CosmeticMods.Count;
            }
            else if (EmulatorModeV200.On)
            {
                var ep = p.SmashPlugins;
                profilePageTextV190.Text = "Emulator plugins: " + ep.Count(i => i.Enabled) + " on · " + ep.Count(i => !i.Enabled) + " off";
                profilePageTextV190.ToolTip = p.Name + " profile (emulator plugin set)\nOn: " + Names(ep, true) + "\nOff: " + Names(ep, false);
            }
            else
            {
                var sw = p.SwitchPlugins;
                profilePageTextV190.Text = "Switch plugins: " + sw.Count(i => i.Enabled) + " on · " + sw.Count(i => !i.Enabled) + " off";
                profilePageTextV190.ToolTip = p.Name + " profile (Switch plugin set)\nOn: " + Names(sw, true) + "\nOff: " + Names(sw, false);
            }
            if (arcProfileBoxV1420 != null && arcTipBaseV190 != null)
                arcProfileBoxV1420.ToolTip = "ARCropolis workspace for the " + p.Name + " profile" + (p.WorkspaceName.Length > 0 ? ": " + p.ArcWorkspaceLabel : "") + ".\n" + arcTipBaseV190;
        }

        string AskProfileNameV190(ProfileNameDialogV190 dlg)
        {
            if (ProfileNameHookForTestV190 != null) return ProfileNameHookForTestV190(dlg);
            if (ProfileTestModeV190) return null;
            dlg.ShowDialog();
            return dlg.Result;
        }

        public void OnNewProfileV190()
        {
            if (profilesV190 == null || profileSwitchingV190) return;
            SyncActiveProfileV190();
            var current = profilesV190.Active.Clone(profilesV190.Active.Name);
            var dlg = new ProfileNameDialogV190(this, "New Profile",
                "The new profile starts as a copy of your current setup (" + current.Plugins.Count + " plugins, " + current.CosmeticMods.Count + " cosmetic mods"
                + (current.WorkspaceName.Length > 0 ? ", ARCropolis workspace " + current.WorkspaceName : "") + "). After creating it, toggle whatever should be different.",
                "", "Create Profile", n => profilesV190.ValidateName(n, null));
            string name = AskProfileNameV190(dlg);
            if (name == null) return;
            string err;
            var p = profilesV190.Create(name, current, out err);
            if (p == null) { SetRowStatusMessage(err); return; }
            FillProfileBoxV190();
            string msg = "Created profile " + p.Name + " from your current setup. Toggle whatever should be different.";
            AppendLog(msg);
            SetRowStatusMessage(msg);
        }

        public ContextMenu BuildProfileManageMenuV190()
        {
            var menu = new ContextMenu { PlacementTarget = manageProfileBtnV190, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var p in profilesV190.Profiles.Where(x => !ProfileStoreV190.IsMain(x.Name)))
            {
                string n = p.Name;
                var r = new MenuItem { Header = "Rename " + n + "…" };
                r.Click += (s, e) => RenameProfileV190(n);
                menu.Items.Add(r);
                bool active = string.Equals(n, profilesV190.ActiveName, StringComparison.OrdinalIgnoreCase);
                var d = new MenuItem { Header = "Delete " + n + (active ? " (switch away first)" : "…"), IsEnabled = !active };
                d.Click += (s, e) => DeleteProfileV190(n);
                menu.Items.Add(d);
            }
            return menu;
        }

        void OpenProfileManageMenuV190()
        {
            if (profilesV190 == null || profileSwitchingV190) return;
            var menu = BuildProfileManageMenuV190();
            if (menu.Items.Count > 0 && !ProfileTestModeV190) menu.IsOpen = true;
        }

        public void RenameProfileV190(string from)
        {
            if (ProfileStoreV190.IsMain(from)) return;
            var dlg = new ProfileNameDialogV190(this, "Rename Profile", "Choose a new name for " + from + ".", from, "Rename", n => profilesV190.ValidateName(n, from));
            string to = AskProfileNameV190(dlg);
            if (to == null) return;
            string err;
            if (profilesV190.Rename(from, to, out err)) { FillProfileBoxV190(); SetRowStatusMessage("Renamed profile " + from + " to " + to.Trim() + "."); }
            else SetRowStatusMessage(err);
        }

        public void DeleteProfileV190(string name)
        {
            if (ProfileStoreV190.IsMain(name)) return;
            if (!ProfileTestModeV190 && MessageBox.Show(this, "Delete the profile \"" + name + "\"? This only removes the saved profile. Nothing on your Switch changes.", "Delete Profile", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            string err;
            if (profilesV190.Delete(name, out err)) { FillProfileBoxV190(); SetRowStatusMessage("Deleted profile " + name + "."); }
            else SetRowStatusMessage(err);
        }

        bool ProfileConnectedV190()
        {
            if (ToggleSourceHookForTest != null) return true;
            if (ProfileTestModeV190) return false;
            return SwitchConnectedV1510 && !isSwitchDisconnectedV152;
        }

        public void RequestProfileSwitchV190(string name)
        {
            if (profilesV190 == null) return;
            var target = profilesV190.Get(name);
            if (target == null || profileSwitchingV190 || string.Equals(target.Name, profilesV190.ActiveName, StringComparison.OrdinalIgnoreCase)) { FillProfileBoxV190(); return; }
            if (MutatingBusyV1435 || (busy && !scanLoading))
            {
                FillProfileBoxV190();
                SetRowStatusMessage("Wait for the current task to finish before switching profiles.");
                return;
            }
            SyncActiveProfileV190();
            var current = profilesV190.Active.Clone(profilesV190.Active.Name);
            var diff = ProfileEngineV190.Diff(current, target);
            bool connected = ProfileConnectedV190();
            string blocked = null;
            if (connected && !ProfileTestModeV190)
            {
                if (scanLoading) blocked = "Your Switch is still being scanned. Wait for the scan to finish, then switch profiles.";
                else if (!PageScannedV165(activePage)) blocked = "Scan your Switch / SD card first, then switch profiles.";
                if (blocked != null) blocked = EmulatorModeV200.Words(blocked);   // v2.0.0
            }
            var dlg = new PushProfileDialogV190(this, diff, connected, blocked);
            bool go;
            if (PushProfileHookForTestV190 != null) go = PushProfileHookForTestV190(dlg);
            else if (ProfileTestModeV190) go = false;
            else { dlg.ShowDialog(); go = dlg.Confirmed; }
            if (!go || !connected || blocked != null)
            {
                FillProfileBoxV190();
                AppendLog("Profile switch to " + target.Name + " cancelled. Nothing was changed.");
                return;
            }
            if (!TryBeginWriteV1737("Pushing profile " + target.Name)) { FillProfileBoxV190(); return; }
            profileSwitchingV190 = true;
            try { CancelBgPreloadV165("switching profiles", false); } catch { }
            if (conflictCtsV1425 != null) { try { conflictCtsV1425.Cancel(); } catch { } }
            profileBoxV190.IsEnabled = false; newProfileBtnV190.IsEnabled = false; manageProfileBtnV190.IsEnabled = false;
            SetRowStatusMessage(EmulatorModeV200.On ? "Applying profile " + target.Name + " to the emulator…" : "Pushing profile " + target.Name + " to the Switch…");
            var snapshot = target.Clone(target.Name);
            var open = ToggleSourceHookForTest ?? OpenSwitchFunc();
            Func<ProfileApplyResultV190> work = () =>
            {
                try
                {
                    var fs = open();
                    var t = fs != null ? PushEngine.Wrap(fs, null) : null;
                    return ProfileEngineV190.Apply(snapshot, diff, fs, t);
                }
                catch (Exception ex) { return new ProfileApplyResultV190 { Refused = true, Message = "Could not push profile " + snapshot.Name + ": " + ex.Message }; }
            };
            if (ProfileTestModeV190) { FinishProfileSwitchV190(snapshot.Name, work()); return; }
            var th = new Thread(() => { var r = work(); Dispatcher.BeginInvoke(new Action(() => FinishProfileSwitchV190(snapshot.Name, r))); });
            th.IsBackground = true;
            th.Start();
        }

        void FinishProfileSwitchV190(string name, ProfileApplyResultV190 res)
        {
            LastProfileApplyForTestV190 = res;
            EndExternalWriteV1435();
            profileBoxV190.IsEnabled = true; newProfileBtnV190.IsEnabled = true; manageProfileBtnV190.IsEnabled = true;
            foreach (var l in res.Log) AppendLog(l);
            foreach (var e in res.Errors) AppendLog(e);
            if (res.Refused)
            {
                profileSwitchingV190 = false;
                FillProfileBoxV190();
                AppendLog(res.Message);
                if (busyText != null) { busyText.Text = res.Message; busyText.Foreground = Amber; }
                if (!ProfileTestModeV190) MessageBox.Show(this, res.Message, EmulatorModeV200.Words("Push Profile to Switch"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                profilesV190.SetActive(name);
                foreach (var r in switchRows.Concat(smashRows).Concat(allRows).Distinct().ToList())
                {
                    ProfileItemV190 it = null;
                    try { it = ProfileEngineV190.FromRow(r, null); } catch { }
                    if (it == null) continue;
                    bool en; string actual;
                    if (!res.States.TryGetValue(it.Path, out en) || !res.RowPaths.TryGetValue(it.Path, out actual)) continue;
                    string old = ProfileEngineV190.FirstPath(r.SwitchPath);
                    if (it.Kind == "Homebrew")
                    {
                        string oldTop = old.ToLowerInvariant().StartsWith(DisableToggle.HomebrewDisabledDir + "/") ? it.DisabledPath : it.Path;
                        string rest = old.Length > oldTop.Length ? old.Substring(oldTop.Length) : "";
                        if (!string.Equals(oldTop, actual, StringComparison.OrdinalIgnoreCase)) r.SwitchPath = actual + rest;
                    }
                    else if (it.Kind != "Sysmodule" && !string.Equals(old, actual, StringComparison.OrdinalIgnoreCase)) r.SwitchPath = actual;
                    if (it.IsCosmetic) r.ModFolder = ProfileEngineV190.NameOf(actual);
                    bool viaPreset = it.IsCosmetic && res.PresetDriven && actual.StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase);
                    if (en)
                    {
                        bool was = DisableToggle.IsDisabledRow(r) || !it.Enabled || r.ArcDisabledByPresetV1422 || (r.Status ?? "") == "Disabled";
                        r.ArcDisabledByPresetV1422 = false;
                        r.IsDisabled = false;
                        if (was)
                        {
                            bool linked = LinkedStatusRule.IsLinked(r);
                            r.Status = linked ? (r.IsCosmeticMod ? "Up to date (GameBanana)" : "Up to date") : "Installed";
                            r.StatusKind = "ok";
                            if (linked && !r.IsCosmeticMod) { try { SourceLinks.ApplyBundleLabels(r); } catch { } }
                            r.Compat = r.IsCosmeticMod ? "SSBU 13.0.5 (ARCropolis)" : "Enabled by profile " + name + ".";
                        }
                    }
                    else if (viaPreset) { r.ArcDisabledByPresetV1422 = true; ArcPresetToggleV1422.MarkDisabledKeepInfoV1424(r); }
                    else { r.ArcDisabledByPresetV1422 = false; DisableToggle.MarkDisabled(r); }
                    r.RaiseToggleChanged();
                }
                if (res.WorkspaceKey.Length > 0)
                {
                    ArcPresetReader.SelectedChoiceKey = res.WorkspaceKey;
                    ArcProfilePrefsV1420.Save(res.WorkspaceKey);
                    var choice = (ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>()).FirstOrDefault(c => c.Key == res.WorkspaceKey);
                    arcSwitchGenV1426++;
                    if (choice != null) ApplyArcPresetChoiceV1426(choice, "live");
                    UpdateArcProfilePickerVisibilityV1420();
                    ArcToolWorkspaceSyncV166.NotifyWorkspaceChanged(res.WorkspaceKey);
                }
                else ReconcileArcRowsV1426();
                BuildFilterPills();
                ApplyRowFilter();
                UpdateSummary();
                UpdatePushButton();
                QueueCategoryRefreshV1420();
                if (galleryModeV1780) RefreshGalleryV1780();
                PublishFromMainV2121("profile");   // v2.1.21
            }
            catch (Exception ex) { AppendLog("Profile " + name + " was pushed, but the list could not refresh: " + ex.Message); }
            profileSwitchingV190 = false;
            FillProfileBoxV190();
            SyncActiveProfileV190();
            if (!ProfileTestModeV190)
            {
                try { if (switchScanned) ModListCacheV1423.Save(false, new List<ComponentRow>(switchRows)); if (smashScanned) ModListCacheV1423.Save(true, new List<ComponentRow>(smashRows)); } catch { }
                if (smashScanned) StartBackgroundConflictScan();
                AfterPageSwitchV165(activePage, false);
            }
            AppendLog(res.Message);
            SetRowStatusMessage(res.Message);
            if (!res.Ok && busyText != null) busyText.Foreground = Amber;
        }
    }
}
