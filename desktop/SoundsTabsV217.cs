// v2.1.7 (Eric): Sounds Mod Manager = Music tab (existing Smash music tracks revamp) + Sound Effects tab
// (same Gallery / Details revamp, selection-gated actions, blue hover/selection, workspace-aware Enabled/Disabled and conflicts,
// full gallery action parity, generous button spacing). Works in Hardware Mode and Emulator Mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        internal ToolRevampHostV216 SfxRevampForTestV217;
        internal TabControl SoundsTabsForTestV217;
        internal Action SfxRefreshForTestV217;

        internal void AddSoundsTabsV217(Window win, DockPanel body, string root)
        {
            var existing = body.Children.Cast<UIElement>().ToList();
            body.Children.Clear();
            var musicBody = new DockPanel();
            foreach (var c in existing)
            {
                var dock = DockPanel.GetDock(c);
                musicBody.Children.Add(c);
                DockPanel.SetDock(c, dock);
            }
            var tabs = new TabControl { Tag = "SoundsTabsV217", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 4, 0, 0) };
            tabs.Items.Add(new TabItem { Header = "Music", Content = musicBody, Tag = "SoundsMusicTabV217" });
            tabs.Items.Add(new TabItem { Header = "Sound Effects", Content = BuildSfxTabV217(win, root), Tag = "SoundsSfxTabV217" });
            body.Children.Add(tabs);
            SoundsTabsForTestV217 = tabs;
        }

        DockPanel BuildSfxTabV217(Window win, string root)
        {
            var body = new DockPanel { Margin = new Thickness(4) };
            var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var filter = new TextBox { Width = 220, Margin = new Thickness(0, 0, 8, 4), ToolTip = "Filter by mod, fighter or category" };
            var onlyConf = new CheckBox { Content = "Conflicts only", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            var filterLabelV2110 = ToolTextV1514("Filter:"); filterLabelV2110.Margin = new Thickness(0, 2, 10, 2);   // v2.1.10 (Eric): clear gap between "Filter:" and the filter box
            top.Children.Add(filterLabelV2110); top.Children.Add(filter); top.Children.Add(onlyConf);
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel(); DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);

            ToolRevampHostV216 revamp = null;
            Action refresh = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) { status.Text = "Connect the Switch SD card to use this tool."; if (revamp != null) revamp.AfterRefresh(); return; }
                string f = (filter.Text ?? "").Trim();
                var all = SfxScannerV217.Scan(root);
                foreach (var e in all)
                {
                    if (onlyConf.IsChecked == true && !e.InConflict) continue;
                    if (f.Length > 0 && (e.ModName + " " + e.Fighter + " " + e.FighterDisplay + " " + e.Category).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var row = new DockPanel { Tag = "SfxRowV217" };
                    var thumb = SfxScannerV217.MakeThumb(e, 40, 28);
                    if (!e.Enabled) thumb.Opacity = 0.55;
                    AttachSfxRowPreviewV2110(thumb, win, e);   // v2.1.10 (Eric): click the Details-view thumbnail to open the preview
                    DockPanel.SetDock(thumb, Dock.Left); row.Children.Add(thumb);
                    var txt = ToolTextV1514(e.ModName + "   " + e.Subtitle, 12.5, e.Enabled ? Brushes.White : Brushes.Gray);
                    txt.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(txt);
                    list.Items.Add(new ListBoxItem { Content = row, Tag = e, Foreground = Brushes.White });
                }
                int off = all.Count(x => !x.Enabled), conf = all.Count(x => x.InConflict);
                status.Text = all.Count + " sound effect entr" + (all.Count == 1 ? "y" : "ies") + ": " + (all.Count - off) + " enabled, " + off + " disabled" + (conf > 0 ? ", " + conf + " conflicting" : "") + ".";
                if (revamp != null) revamp.AfterRefresh();
            };
            ComboBox arcCombo;
            top.Children.Insert(0, BuildArcWorkspaceBarV166(win, root, key => refresh(), out arcCombo));
            filter.TextChanged += (s, e) => refresh();
            onlyConf.Click += (s, e) => refresh();
            btns.Children.Add(ToolBtnV1514("Refresh", () => refresh()));

            Func<ListBoxItem, SfxEntryV217> sfxOf = li => li == null ? null : li.Tag as SfxEntryV217;
            revamp = new ToolRevampHostV216(false, win, body, list, status, () => refresh(),
                () =>
                {
                    var e = sfxOf(list.SelectedItem as ListBoxItem);
                    if (e == null) { status.Text = "Select a sound effect mod first."; return; }
                    SdWriteGuardV162("Toggling sound effect mod", () => { status.Text = WorkspaceStateV217.ToggleWithConflictWarningV2116(win, root, e.ModPath, e.ModName, e.Enabled, null); });
                    refresh();
                },
                () =>
                {
                    var li = list.SelectedItem as ListBoxItem;
                    var e = sfxOf(li);
                    if (e == null) { status.Text = "Select a sound effect mod first."; return; }
                    Border tb = null;
                    var rowp = li.Content as DockPanel;
                    if (rowp != null) tb = rowp.Children.OfType<Border>().FirstOrDefault(x => Convert.ToString(x.Tag).StartsWith("SfxThumbV217", StringComparison.Ordinal));
                    ImageSource src = tb != null ? ModThumbnailsV161.ExtractImageSource(tb) : null;
                    if (src == null && revamp != null && revamp.PaneImage != null) src = revamp.PaneImage.Source;
                    if (src == null) { status.Text = "No preview image for " + e.ModName + " yet."; return; }
                    ImageLightbox.Show(win, e.ModName + " - " + e.FighterDisplay, "", src);
                },
                li =>
                {
                    var e = sfxOf(li);
                    if (e == null) return "";
                    return !string.IsNullOrEmpty(e.SampleFile) && File.Exists(e.SampleFile) ? e.SampleFile : e.ModPath;
                },
                li =>
                {
                    var e = sfxOf(li);
                    if (e == null) return null;
                    var b = SfxScannerV217.MakeThumb(e, 160, 90);
                    if (!e.Enabled) b.Opacity = 0.8;
                    return b;
                });
            revamp.Bridge = MakeToolBridgeV217(root, win, false);
            revamp.SfxModeV217 = true;
            revamp.Build(top, btns);
            SfxRevampForTestV217 = revamp;
            SfxRefreshForTestV217 = refresh;
            refresh();
            return body;
        }
    }
}
