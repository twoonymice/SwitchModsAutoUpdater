// v2.1.7 (Eric): Stage Mod Manager + Music Mod Manager action parity with the main Smash Mods gallery.
// - Every item-specific button starts disabled/grayed out (app disabled styling, no layout shift) until an item is selected,
//   and is grayed out again when the selection clears; capability-specific actions stay grayed when unavailable.
// - Gallery cards and Details rows use the exact main Smash Mods gallery hover / selected blue brushes.
// - Toolbar + right-click menu: Preview Image / Play-Stop, Open File Location, Enable / Disable, Uninstall, Revert,
//   Update / Reinstall, Open Source Page, Link / Edit Source URL, Show Conflicts, Copy Mod Name, Copy Path, plus the
//   existing tool actions (Swap Stage Folder / Swap Slot, Edit Title, Info). Secondary actions live in "More" and the menu.
// - Keyboard: Enter = Preview/Play, Delete = Uninstall (confirm), Ctrl+C = Copy Path.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed class ToolActionBridgeV217
    {
        public Func<string, string, ComponentRow> RowFor;          // mod folder name, mod path -> main-list row (or synthetic)
        public Func<ComponentRow, string> SourceUrl;
        public Action<ComponentRow, Action> Uninstall;             // existing UninstallDialog (asks for confirmation)
        public Action<ComponentRow, Action> Revert;                // existing RevertDialogV1727
        public Action<ComponentRow, Action> Update;                // existing update / reinstall flow
        public Action<ComponentRow> LinkSource;
        public Action<ComponentRow> ResetSource;
        public Func<ComponentRow, bool> HasCustomSource;
        public Func<string, bool> HasBackup;                      // local backup exists for this mod
        public Action<string> OpenConflicts;                      // existing conflict detector
        public Action<ComponentRow, Window> OpenDetails;           // v2.1.15: existing Mod Details view
        public Action PlayStop;                                   // music only
        public Func<bool> IsPlaying;                              // music only
        public Action<Window, ListBoxItem> PreviewOverride;        // optional
        public string Root = "";
        public TextBlock WorkspaceLabel;
    }

    public sealed partial class ToolRevampHostV216
    {
        public ToolActionBridgeV217 Bridge;
        public readonly Dictionary<string, Button> ActionButtonsV217 = new Dictionary<string, Button>(StringComparer.Ordinal);
        public readonly Dictionary<string, MenuItem> MenuItemsV217 = new Dictionary<string, MenuItem>(StringComparer.Ordinal);
        public Button MoreButtonV217;
        readonly List<Button> legacyItemButtonsV217 = new List<Button>();
        Panel actionBarV217;
        bool parityBuiltV217;

        static readonly Brush DisBgV217 = Frozen(UiThemeV1423.DisabledBgColor);
        static readonly Brush DisBorderV217 = Frozen(UiThemeV1423.DisabledBorderColor);
        static readonly Brush DisFgV217 = Frozen(UiThemeV1423.DisabledFgColor);
        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static void ApplyDisabledStyleV217(Button b)
        {
            var st = new Style(typeof(Button));
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            st.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            var dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            dis.Setters.Add(new Setter(Control.BackgroundProperty, DisBgV217));
            dis.Setters.Add(new Setter(Control.BorderBrushProperty, DisBorderV217));
            dis.Setters.Add(new Setter(Control.ForegroundProperty, DisFgV217));
            dis.Setters.Add(new Setter(UIElement.OpacityProperty, UiThemeV1423.DisabledContentOpacity));
            st.Triggers.Add(dis);
            b.Style = st;
        }

        Button ActionButtonV217(string key, string text, Action act)
        {
            var b = ToolRevampV216.ToggleButton(text, key + "V217");
            MainListButtonStyleV2118.Apply(b, MainListButtonStyleV2118.KindForLabel(text));   // v2.1.18
            MainListButtonStyleV2118.ApplyMenuSize(b);
            b.IsEnabled = false;
            b.Click += delegate { if (SelectedItem() == null && key != "More") return; try { act(); } catch (Exception ex) { status.Text = text + " failed: " + ex.Message; } };
            ActionButtonsV217[key] = b;
            return b;
        }

        MenuItem MenuActionV217(ContextMenu cm, string key, string text, Action act)
        {
            var mi = new MenuItem { Header = text, Tag = key + "MenuV217" };
            mi.Click += delegate { if (SelectedItem() == null) return; try { act(); } catch (Exception ex) { status.Text = text + " failed: " + ex.Message; } };
            cm.Items.Add(mi);
            MenuItemsV217[key] = mi;
            return mi;
        }

        // ---------- selection helpers ----------
        public string ModNameOfV217(ListBoxItem li)
        {
            if (li == null) return "";
            var s = li.Tag as StageModEntryV160; if (s != null) return s.ModName ?? "";
            var x = li.Tag as SfxEntryV217; if (x != null) return x.ModName ?? "";
            var m = li.Tag as BgmTrackV1514; return m != null ? (m.ModName ?? "") : "";
        }
        public string ModPathOfV217(ListBoxItem li)
        {
            if (li == null) return "";
            var s = li.Tag as StageModEntryV160; if (s != null) return s.ModPath ?? "";
            var x = li.Tag as SfxEntryV217; if (x != null) return x.ModPath ?? "";
            var m = li.Tag as BgmTrackV1514; return m != null ? (m.ModPath ?? "") : "";
        }
        static bool EnabledOfV217(ListBoxItem li)
        {
            if (li == null) return false;
            var s = li.Tag as StageModEntryV160; if (s != null) return s.Enabled;
            var x = li.Tag as SfxEntryV217; if (x != null) return x.Enabled;
            var m = li.Tag as BgmTrackV1514; return m != null && m.Enabled;
        }
        ComponentRow RowOfV217(ListBoxItem li)
        {
            if (li == null || Bridge == null || Bridge.RowFor == null) return null;
            try { return Bridge.RowFor(ModNameOfV217(li), ModPathOfV217(li)); } catch { return null; }
        }
        string SourceUrlOfV217(ListBoxItem li)
        {
            var r = RowOfV217(li);
            if (r == null || Bridge == null || Bridge.SourceUrl == null) return "";
            try { return Bridge.SourceUrl(r) ?? ""; } catch { return ""; }
        }
        bool LocalPathOkV217(ListBoxItem li)
        {
            if (li == null) return false;
            try { string p = pathOf(li); return !string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)); } catch { return false; }
        }

        void BuildParityV217(Panel btns, Panel top)
        {
            if (parityBuiltV217) return;
            parityBuiltV217 = true;
            actionBarV217 = btns;
            // v2.1.7 (Eric): generous breathing room between the action buttons and the list / gallery above.
            btns.Margin = new Thickness(btns.Margin.Left, 16, btns.Margin.Right, Math.Max(6, btns.Margin.Bottom));
            Host.Margin = new Thickness(Host.Margin.Left, Host.Margin.Top, Host.Margin.Right, 6);

            // Existing tool buttons: keep global ones, move item-specific ones into the parity layout.
            var legacy = btns.Children.OfType<Button>().ToList();
            foreach (var b in legacy)
            {
                string t = Convert.ToString(b.Content) ?? "";
                if (t == "Refresh") continue;
                btns.Children.Remove(b);
                if (t == "Toggle Enable / Disable" || t == "Play" || t == "Stop") continue;   // replaced by the parity buttons
                legacyItemButtonsV217.Add(b);
                ApplyDisabledStyleV217(b);
                b.IsEnabled = false;
            }

            var prev = ActionButtonV217("Preview", Music ? "Play / Stop" : "Preview Image", delegate { DoPreviewOrPlayV217(); });
            prev.ToolTip = Music ? "Play the selected track (Enter); click again to stop." : "Open the selected stage preview in the thumbnail viewer (Enter).";
            var loc = ActionButtonV217("Location", "Open File Location", delegate { OpenLocationSelected(); });
            var tog = ActionButtonV217("Toggle", "Enable / Disable", delegate { if (toggle != null) { toggle(); RefreshSoonV217(); } });
            var un = ActionButtonV217("Uninstall", "Uninstall", delegate { DoUninstallV217(); });
            var rev = ActionButtonV217("Revert", "Revert", delegate { DoRevertV217(); });
            btns.Children.Add(prev); btns.Children.Add(loc); btns.Children.Add(tog); btns.Children.Add(un); btns.Children.Add(rev);

            var more = ToolRevampV216.ToggleButton("More \u25BE", "MoreActionsV217");
            ApplyDisabledStyleV217(more);
            more.IsEnabled = false;
            MoreButtonV217 = more;
            more.ToolTip = "More actions for the selected item (also on right-click).";
            btns.Children.Add(more);

            var cm = new ContextMenu();
            if (OpenSoundsV2120 != null) MenuActionV217(cm, "OpenSounds", "Open Sounds List", delegate { OpenSoundsV2120(SelectedItem()); });
            MenuActionV217(cm, "Preview", Music ? "Play / Stop" : "Preview Image", delegate { DoPreviewOrPlayV217(); });
            if (Music) MenuActionV217(cm, "Artwork", "Preview Artwork", delegate { DoArtworkV217(); });
            MenuActionV217(cm, "Location", "Open File Location", delegate { OpenLocationSelected(); });
            MenuActionV217(cm, "Toggle", "Enable / Disable", delegate { if (toggle != null) { toggle(); RefreshSoonV217(); } });
            cm.Items.Add(new Separator());
            MenuActionV217(cm, "Update", "Update / Reinstall", delegate { DoUpdateV217(); });
            MenuActionV217(cm, "Revert", "Revert / Restore Backup", delegate { DoRevertV217(); });
            MenuActionV217(cm, "Uninstall", "Uninstall\u2026", delegate { DoUninstallV217(); });
            cm.Items.Add(new Separator());
            MenuActionV217(cm, "OpenSource", "Open Source Page", delegate { var u = SourceUrlOfV217(SelectedItem()); if (u.Length > 0) BrowserLinks.Open(u); });
            MenuActionV217(cm, "LinkSource", "Link / Edit Source URL\u2026", delegate { var r = RowOfV217(SelectedItem()); if (r != null && Bridge.LinkSource != null) { Bridge.LinkSource(r); RefreshSoonV217(); } });
            MenuActionV217(cm, "ResetSource", "Reset Source to Default", delegate { var r = RowOfV217(SelectedItem()); if (r != null && Bridge.ResetSource != null) { Bridge.ResetSource(r); RefreshSoonV217(); } });
            MenuActionV217(cm, "Conflicts", "Show Conflicts", delegate { ShowConflictsV217(); });
            if (legacyItemButtonsV217.Count > 0) cm.Items.Add(new Separator());
            foreach (var lb in legacyItemButtonsV217)
            {
                var cap = lb;
                var mi = new MenuItem { Header = Convert.ToString(lb.Content), Tag = "LegacyMenuV217" };
                mi.Click += delegate { if (SelectedItem() != null && cap.IsEnabled) cap.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
                cm.Items.Add(mi);
                legacyMenuV217.Add(mi);
            }
            cm.Items.Add(new Separator());
            MenuActionV217(cm, "CopyName", "Copy Mod Name", delegate { var li = SelectedItem(); if (li != null) ToolRevampV216.CopyText(ModNameOfV217(li), status); });
            MenuActionV217(cm, "CopyPath", "Copy Path", delegate { var li = SelectedItem(); if (li != null) ToolRevampV216.CopyText(pathOf(li), status); });
            GalleryScroll.ContextMenu = cm;
            list.ContextMenu = cm;
            more.ContextMenu = cm;
            more.Click += delegate { cm.PlacementTarget = more; cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; cm.IsOpen = true; };
            cm.Opened += delegate { UpdateActionsV217(); };

            list.SelectionChanged += delegate { SyncCards(); UpdatePane(); UpdateActionsV217(); };
            GalleryScroll.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                var d = e.OriginalSource as DependencyObject;
                while (d != null && d != GalleryScroll)
                {
                    if (d is Border && cards.ContainsValue(d as Border)) return;
                    d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
                }
                if (list.SelectedItem != null) { list.SelectedItem = null; SyncCards(); UpdatePane(); UpdateActionsV217(); }
            };

            ApplyDetailsStyleV217();
            win.PreviewKeyDown += OnKeyV217;

            // Preview pane click opens the thumbnail viewer.
            Pane.Cursor = Cursors.Hand;
            Pane.ToolTip = "Click to open the thumbnail viewer";
            Pane.MouseLeftButtonUp += delegate { if (SelectedItem() != null) DoArtworkV217(); };

            if (Bridge != null && Bridge.WorkspaceLabel == null && top != null)
            {
                Bridge.WorkspaceLabel = new TextBlock { Foreground = ToolRevampV216.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 4), Tag = Music ? "MusicWorkspaceLabelV217" : "StageWorkspaceLabelV217" };
            }
            if (Bridge != null && Bridge.WorkspaceLabel != null && top != null && !top.Children.Contains(Bridge.WorkspaceLabel)) top.Children.Add(Bridge.WorkspaceLabel);
            UpdateWorkspaceLabelV217();
            UpdateActionsV217();
        }
        readonly List<MenuItem> legacyMenuV217 = new List<MenuItem>();

        void RefreshSoonV217()
        {
            try { win.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { UpdateActionsV217(); UpdateWorkspaceLabelV217(); })); } catch { }
        }

        public void UpdateWorkspaceLabelV217()
        {
            try
            {
                if (Bridge == null || Bridge.WorkspaceLabel == null) return;
                if (WorkspaceV2123 == null && FastPendingV2123) return;   // v2.1.23: read by the background scan
                var ws = WorkspaceV2123 ?? WorkspaceStateV217.Read(Bridge.Root, null);
                Bridge.WorkspaceLabel.Text = ws.HasPreset ? ws.Label : "Folder Mode";
                Bridge.WorkspaceLabel.ToolTip = ws.HasPreset
                    ? "Enabled / Disabled and conflicts follow the selected ARCropolis workspace preset."
                    : "Enabled / Disabled follows the ultimate/mods and ultimate/disabled_mods folders.";
            }
            catch { }
        }

        // ---------- gating ----------
        void SetGateV217(string key, bool on)
        {
            Button b; if (ActionButtonsV217.TryGetValue(key, out b)) b.IsEnabled = on;
            MenuItem m; if (MenuItemsV217.TryGetValue(key, out m)) m.IsEnabled = on;
        }

        public void UpdateActionsV217()
        {
            if (!parityBuiltV217) return;
            var li = SelectedItem();
            bool sel = li != null;
            string url = sel ? SourceUrlOfV217(li) : "";
            bool backup = false;
            if (sel && Bridge != null && Bridge.HasBackup != null) { try { backup = Bridge.HasBackup(ModNameOfV217(li)); } catch { } }
            bool local = sel && LocalPathOkV217(li);
            SetGateV217("Preview", sel);
            SetGateV217("OpenSounds", sel);
            SetGateV217("Artwork", sel);
            SetGateV217("Location", local);
            SetGateV217("Toggle", sel);
            SetGateV217("Uninstall", sel && Bridge != null && Bridge.Uninstall != null);
            SetGateV217("Revert", sel && backup && Bridge.Revert != null);
            SetGateV217("Update", sel && url.Length > 0 && Bridge != null && Bridge.Update != null);
            SetGateV217("OpenSource", sel && url.Length > 0);
            SetGateV217("LinkSource", sel && Bridge != null && Bridge.LinkSource != null);
            bool custom = false;
            if (sel && Bridge != null && Bridge.HasCustomSource != null) { var r = RowOfV217(li); try { custom = r != null && Bridge.HasCustomSource(r); } catch { } }
            SetGateV217("ResetSource", custom);
            MenuItem rs; if (MenuItemsV217.TryGetValue("ResetSource", out rs)) rs.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            SetGateV217("Conflicts", sel);
            SetGateV217("CopyName", sel);
            SetGateV217("CopyPath", sel);
            foreach (var b in legacyItemButtonsV217) b.IsEnabled = sel;
            if (MoreButtonV217 != null) MoreButtonV217.IsEnabled = sel;
            foreach (var m in legacyMenuV217) m.IsEnabled = sel;
            if (sel)
            {
                Button tb; if (ActionButtonsV217.TryGetValue("Toggle", out tb)) { tb.Content = EnabledOfV217(li) ? "Disable" : "Enable"; MainListButtonStyleV2118.Apply(tb, EnabledOfV217(li) ? "toggle-disable" : "toggle-enable"); }
                MenuItem tm; if (MenuItemsV217.TryGetValue("Toggle", out tm)) tm.Header = EnabledOfV217(li) ? "Disable" : "Enable";
                if (Music)
                {
                    bool playing = false;
                    if (Bridge != null && Bridge.IsPlaying != null) { try { playing = Bridge.IsPlaying(); } catch { } }
                    Button pb; if (ActionButtonsV217.TryGetValue("Preview", out pb)) pb.Content = playing ? "Stop" : "Play";
                }
            }
            else
            {
                Button tb; if (ActionButtonsV217.TryGetValue("Toggle", out tb)) tb.Content = "Enable / Disable";
                MenuItem tm; if (MenuItemsV217.TryGetValue("Toggle", out tm)) tm.Header = "Enable / Disable";
                if (Music) { Button pb; if (ActionButtonsV217.TryGetValue("Preview", out pb)) pb.Content = "Play / Stop"; }
            }
        }

        public bool AllItemButtonsDisabledV217()
        {
            if (ActionButtonsV217.Count == 0) return false;
            if (ActionButtonsV217.Values.Any(b => b.IsEnabled)) return false;
            if (legacyItemButtonsV217.Any(b => b.IsEnabled)) return false;
            if (MoreButtonV217 != null && MoreButtonV217.IsEnabled) return false;
            return true;
        }

        // ---------- actions ----------
        void DoArtworkV217()
        {
            if (SelectedItem() == null) { status.Text = "Select an item first."; return; }
            if (preview != null) preview();
        }

        void DoPreviewOrPlayV217()
        {
            if (SelectedItem() == null) { status.Text = "Select an item first."; return; }
            if (Music && Bridge != null && Bridge.PlayStop != null) { Bridge.PlayStop(); RefreshSoonV217(); return; }
            DoArtworkV217();
        }

        void DoUninstallV217()
        {
            var li = SelectedItem();
            var r = RowOfV217(li);
            if (r == null || Bridge.Uninstall == null) { status.Text = "Select an item first."; return; }
            Bridge.Uninstall(r, delegate { if (refresh != null) refresh(); });
        }

        void DoRevertV217()
        {
            var r = RowOfV217(SelectedItem());
            if (r == null || Bridge.Revert == null) return;
            Bridge.Revert(r, delegate { if (FastV2123) SoundsScanCacheV2123.Invalidate(ModConflictDetector.ExtractModFolderName(r)); if (refresh != null) refresh(); });
        }

        void DoUpdateV217()
        {
            var r = RowOfV217(SelectedItem());
            if (r == null || Bridge.Update == null) return;
            Bridge.Update(r, delegate { if (FastV2123) SoundsScanCacheV2123.Invalidate(ModConflictDetector.ExtractModFolderName(r)); if (refresh != null) refresh(); });
        }

        void ShowConflictsV217()
        {
            var li = SelectedItem();
            if (li == null) return;
            string key = "";
            var s = li.Tag as StageModEntryV160; if (s != null) key = s.StageFolder;
            var m = li.Tag as BgmTrackV1514; if (m != null) key = m.TrackId;
            var x = li.Tag as SfxEntryV217; if (x != null) key = x.Key;
            var names = new List<string>();
            conflictKeyV217 = "";
            foreach (var o in list.Items.OfType<ListBoxItem>())
            {
                var os = o.Tag as StageModEntryV160; var om = o.Tag as BgmTrackV1514; var ox = o.Tag as SfxEntryV217;
                bool en = EnabledOfV217(o);
                string k = os != null ? os.StageFolder : (om != null ? om.TrackId : (ox != null ? ox.Key : ""));
                if (en && string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) names.Add(ModNameOfV217(o));
            }
            if (names.Count > 1)
            {
                conflictKeyV217 = key;
                status.Text = "Conflict on " + key + ": " + names.Count + " enabled mods in the active workspace: " + string.Join(", ", names.Distinct().ToArray()) + ".";
            }
            else status.Text = "No conflict: " + key + " is touched by only one enabled mod in the active workspace.";
            SyncCards();
        }
        string conflictKeyV217 = "";

        void OnKeyV217(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox) return;
            // v2.1.20: hidden tabs must not react (Delete/Enter) while the sound view or another tab is showing.
            if (OpenSoundsV2120 != null && !Host.IsVisible && !Program.SelfTestRunV1422) return;
            var li = SelectedItem();
            if (li == null) return;
            if (e.Key == Key.Enter) { DoPreviewOrPlayV217(); e.Handled = true; }
            else if (e.Key == Key.Delete) { if (Bridge != null && Bridge.Uninstall != null) DoUninstallV217(); e.Handled = true; }
            else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) { ToolRevampV216.CopyText(pathOf(li), status); e.Handled = true; }
        }

        // ---------- Details view hover / selection ----------
        void ApplyDetailsStyleV217()
        {
            var st = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
            var tpl = new ControlTemplate(typeof(ListBoxItem));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            st.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            st.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            st.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            st.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(2, 1, 2, 1)));
            st.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Control.BackgroundProperty, MainWindow.GalleryCardHoverBgV17119));
            hov.Setters.Add(new Setter(Control.BorderBrushProperty, MainWindow.RowHoverBorderV1431));
            st.Triggers.Add(hov);
            var sel = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            sel.Setters.Add(new Setter(Control.BackgroundProperty, MainWindow.GalleryCardSelectedBgV17127));
            sel.Setters.Add(new Setter(Control.BorderBrushProperty, MainWindow.RowHoverBorderV1431));
            st.Triggers.Add(sel);
            list.ItemContainerStyle = st;
        }

        // ---------- Gallery card painting (exact main gallery brushes) ----------
        public void PaintCardV217(Border card, ListBoxItem li, bool hover)
        {
            bool on = ReferenceEquals(li, SelectedItem());
            if (hover && !on)
            {
                card.Background = MainWindow.GalleryCardHoverBgV17119;
                card.BorderBrush = MainWindow.RowHoverBorderV1431;
            }
            else if (on)
            {
                card.Background = MainWindow.GalleryCardSelectedBgV17127;
                card.BorderBrush = MainWindow.RowHoverBorderV1431;
            }
            else
            {
                bool conflict = conflictKeyV217.Length > 0 && KeyOfV217(li) == conflictKeyV217 && EnabledOfV217(li);
                card.Background = EnabledOfV217(li) ? ToolRevampV216.CardBg : ToolRevampV216.CardOffBg;
                card.BorderBrush = conflict ? ToolRevampV216.WarnFg : ToolRevampV216.Edge;
            }
            card.BorderThickness = new Thickness(1);
        }

        static string KeyOfV217(ListBoxItem li)
        {
            var s = li.Tag as StageModEntryV160; if (s != null) return s.StageFolder ?? "";
            var x = li.Tag as SfxEntryV217; if (x != null) return x.Key ?? "";
            var m = li.Tag as BgmTrackV1514; return m != null ? (m.TrackId ?? "") : "";
        }
    }
}

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        // v2.1.7: bridge from Stage Mod Manager / Music Mod Manager to the main Smash Mods list actions.
        internal ToolActionBridgeV217 MakeToolBridgeV217(string root, Window owner, bool music)
        {
            var br = new ToolActionBridgeV217 { Root = root ?? "" };
            br.RowFor = (folder, modPath) =>
            {
                if (string.IsNullOrEmpty(folder)) return null;
                ComponentRow hit = null;
                try
                {
                    hit = smashRows.Concat(allRows).Concat(switchRows).Distinct().FirstOrDefault(r => r != null && r.IsCosmeticMod
                        && string.Equals(ModConflictDetector.ExtractModFolderName(r), folder, StringComparison.OrdinalIgnoreCase));
                }
                catch { }
                bool disabledFolder = false;
                try { disabledFolder = (modPath ?? "").Replace('/', '\\').IndexOf("\\ultimate\\disabled_mods\\", StringComparison.OrdinalIgnoreCase) >= 0; } catch { }
                if (hit != null && !disabledFolder) return hit;
                return new ComponentRow
                {
                    Component = hit != null ? hit.Component : folder, ModFolder = folder, IsCosmeticMod = true,
                    SwitchPath = (disabledFolder ? "ultimate/disabled_mods/" : "ultimate/mods/") + folder,
                    Installed = "Installed", Status = "Unknown", StatusKind = "unknown",
                    Repo = hit != null ? hit.Repo : "", GameBananaId = hit != null ? hit.GameBananaId : ""
                };
            };
            br.SourceUrl = r => SourceUrlV1780(r);
            br.Uninstall = (r, after) =>
            {
                if (r == null || MutatingBusyV1435) return;
                var req = UninstallEngine.BuildRequest(r, Catalog.Load());
                var dlg = new UninstallDialog(owner ?? this, req, OpenSwitchFunc(), l => AppendLog(l), () =>
                {
                    try
                    {
                        var real = smashRows.Concat(allRows).Concat(switchRows).Distinct().FirstOrDefault(x => x != null
                            && string.Equals(ModConflictDetector.ExtractModFolderName(x), ModConflictDetector.ExtractModFolderName(r), StringComparison.OrdinalIgnoreCase));
                        if (real != null) RemoveUninstalledRowInPlace(real);
                    }
                    catch { }
                    if (!Program.SelfTestRunV1422 || ModSyncInSelfTestV2121) ModStateBusV2121.Publish(root, "uninstall", true, ModConflictDetector.ExtractModFolderName(r));   // v2.1.21: also for mods without a main row
                    if (after != null) after();
                });
                ShowModelessV1736(dlg);
            };
            br.Revert = (r, after) =>
            {
                var dlg = new RevertDialogV1727(owner ?? this, r, OpenSwitchFunc(), l => AppendLog(l), () => { if (after != null) after(); });
                ShowDetailsWindowV1777(owner ?? this, dlg);
            };
            br.Update = (r, after) => { OnRowUpdateClick(r); if (after != null) after(); };
            br.LinkSource = r => OpenLinkSourceFor(r);
            br.ResetSource = r =>
            {
                SourceLinks.ResetCustom(SourceLinks.RowKey(r));
                AppendLog("Reset source of " + r.Component + " to the catalog default.");
                RefreshRowSourceInPlace(r);
            };
            br.HasCustomSource = r => { try { return SourceLinks.HasCustom(SourceLinks.RowKey(r)); } catch { return false; } };
            br.HasBackup = name =>
            {
                try
                {
                    if (RevertEngineV1727.LocalFor(name).Count > 0) return true;
                    var row = br.RowFor(name, "");
                    return row != null && !string.IsNullOrEmpty(row.Repo);
                }
                catch { return false; }
            };
            br.OpenConflicts = f => OpenConflictDetector(f);
            br.OpenDetails = (r, origin) => OpenDetailsForRowV1735(r, false, origin ?? owner);   // v2.1.15
            return br;
        }
    }
}
