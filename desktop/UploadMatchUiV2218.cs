using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class UploadMatchV2218
    {
        public static Func<string, List<string>, int> PromptHookForTest;

        public static UploadLinkV2218 Prompt(Window owner, string folder, string modId, string page, Result r)
        {
            if (r == null || r.Options.Count == 0)
            {
                if (PromptHookForTest == null && !Program.SelfTestRunV1422)
                    MessageBox.Show("No GameBanana uploads could be loaded for " + folder + ". The page link is kept; nothing was installed.", "Choose GameBanana upload", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
            var options = r.Options.OrderByDescending(o => r.Ties.Contains(o) ? 1 : 0).ThenByDescending(o => o.Score).ToList();
            var labels = options.Select(o => Display(page, o.Upload.Name, o.Upload.Description, o.Subfolder, "")
                + (o.Upload.Id.Length > 0 ? "  [#" + o.Upload.Id + "]" : "")).ToList();
            int index = -1;
            if (PromptHookForTest != null) index = PromptHookForTest(folder, labels);
            else
            {
                var w = new Window
                {
                    Title = "Choose GameBanana upload — " + folder, Width = 680, Height = 440,
                    WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                    Background = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B)), Foreground = Brushes.White,
                    ResizeMode = ResizeMode.CanResizeWithGrip
                };
                if (owner != null) { try { w.Owner = owner; } catch { } }
                try { UiThemeV1423.ApplyToWindow(w); } catch { }
                var panel = new DockPanel { Margin = new Thickness(16) };
                var text = new TextBlock
                {
                    Text = (r.Link != null && r.Link.Ambiguous
                        ? "The page link is kept, but more than one upload or variant could match \"" + folder + "\", or none matched clearly. "
                        : "") + "Choose the upload for \"" + folder + "\". Updates will use this upload.",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
                };
                DockPanel.SetDock(text, Dock.Top); panel.Children.Add(text);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
                var ok = new Button { Content = "Use selected upload", Padding = new Thickness(12, 5, 12, 5), IsEnabled = false, IsDefault = true };
                var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
                buttons.Children.Add(ok); buttons.Children.Add(cancel);
                DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
                var list = new ListBox();
                foreach (var l in labels) list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = l, TextWrapping = TextWrapping.Wrap }, Padding = new Thickness(4) });
                list.SelectionChanged += (s, e) => ok.IsEnabled = list.SelectedIndex >= 0;
                list.MouseDoubleClick += (s, e) => { if (list.SelectedIndex >= 0) w.DialogResult = true; };
                ok.Click += (s, e) => { if (list.SelectedIndex >= 0) w.DialogResult = true; };
                panel.Children.Add(list);
                w.Content = panel;
                if (w.ShowDialog() == true) index = list.SelectedIndex;
            }
            if (index < 0 || index >= options.Count) return null;
            var chosen = MakeLink(modId, options[index]);
            chosen.Manual = true;
            return chosen;
        }

        // Resolve an existing link for Update / Install. The user is prompted when the upload is ambiguous.
        public static UploadLinkV2218 ChooseForExisting(Window owner, string folder, GbModProfile profile)
        {
            if (profile == null) return null;
            var m = GetMapping(folder);
            if (m == null || m.ModId != profile.ModId)
                m = new GbModMapping { Folder = folder, ModId = profile.ModId, Name = profile.Name, Url = profile.ProfileUrl };
            Result r = Resolve(m, profile, true);
            UploadLinkV2218 link = r.Link;
            if (link == null || !link.Resolved)
            {
                link = Prompt(owner, folder, profile.ModId, profile.Name, r);
                SaveLink(folder, profile.ModId, link ?? r.Link);
                return link;
            }
            SaveLink(folder, profile.ModId, link);
            return link;
        }

        public static FrameworkElement CreatePanel(Window owner, string folder, string modId, string page, bool allowPending)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 4), Tag = "UploadLinkV2218" };
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Tag = "UploadLinkLabelV2218" };
            var button = new Button { Content = "Choose upload…", Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 0), Tag = "ChooseUploadV2218" };
            panel.Children.Add(label);
            panel.Children.Add(button);

            Action render = null;
            render = delegate
            {
                UploadLinkV2218 link = null;
                bool saved = false;
                try
                {
                    GbModMapping m;
                    if (SourceLinkSnapshotV189.Mappings().TryGetValue(folder ?? "", out m) && m != null && m.ModId == modId && m.Upload != null)
                    { link = m.Upload; saved = true; }
                }
                catch { }
                lock (gate)
                {
                    UploadLinkV2218 p;
                    if (allowPending && pending.TryGetValue(Key(folder, modId), out p)) link = p;
                }
                var cached = CachedResult(folder, modId);
                if (link == null && cached != null) link = cached.Link;
                if (link != null)
                {
                    label.Text = DisplayLink(page, link);
                    if (link.ShowWarningV2225) label.Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xA6, 0x23));
                    else label.ClearValue(TextBlock.ForegroundProperty);
                    panel.Visibility = Visibility.Visible;
                }
                else
                {
                    label.Text = (page ?? "GameBanana") + " — upload not identified yet";
                    panel.Visibility = Visibility.Visible;
                }
                button.Content = link == null || !link.Resolved ? "Choose upload…" : "Change upload…";
                button.Visibility = link != null && link.Resolved && cached != null && cached.Options.Count <= 1 ? Visibility.Collapsed : Visibility.Visible;
            };
            button.Click += delegate
            {
                button.IsEnabled = false;
                var t = new Thread(() =>
                {
                    Result r = null;
                    try
                    {
                        var prof = Program.SelfTestRunV1422 ? CachedProfile(modId) : GameBananaClient.FetchProfile(modId, true);
                        var m = GetMapping(folder);
                        if (m == null || m.ModId != modId) m = new GbModMapping { Folder = folder, ModId = modId, Name = page };
                        r = Resolve(m, prof, true);
                    }
                    catch { }
                    panel.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        button.IsEnabled = true;
                        var chosen = Prompt(owner ?? Window.GetWindow(panel), folder, modId, page, r);
                        if (chosen != null)
                        {
                            var m = GetMapping(folder);
                            if (allowPending) RememberPending(folder, modId, chosen);
                            else if (m != null && m.ModId == modId) SaveLink(folder, modId, chosen);
                            else RememberPending(folder, modId, chosen);
                        }
                        render();
                    }));
                });
                t.IsBackground = true;
                t.Start();
            };
            render();

            // v2.2.25: fresh and cached Quick Scan results both use this panel.
            if (!Program.SelfTestRunV1422)
                panel.Loaded += delegate { QueueUploadCheckV2225(folder, modId, page, panel, render, false); };

            // Existing links made before this version: identify their upload in the background when Details is opened.
            if (!allowPending && !Program.SelfTestRunV1422)
            {
                var existing = GetMapping(folder);
                if (existing != null && existing.ModId == modId && existing.Upload == null)
                {
                    var t = new Thread(() =>
                    {
                        try
                        {
                            var m = GetMapping(folder);
                            if (m == null || m.ModId != modId) return;
                            var prof = GameBananaClient.FetchProfile(modId, true);
                            var r = Resolve(m, prof, true);
                            var now = GetMapping(folder);
                            if (now != null && now.ModId == modId && now.Upload == null && r.Options.Count > 0)
                                SaveLink(folder, modId, r.Link);
                        }
                        catch { }
                        try { panel.Dispatcher.BeginInvoke(new Action(() => render())); } catch { }
                    });
                    t.IsBackground = true;
                    t.Start();
                }
            }
            return panel;
        }
    }
}
