// v1.6.7: Drag-and-drop re-slotting in Fighter Slots (c00-c07).
//  - Each mod in a slot is a card Border (Cursor = Hand). Grabbing anywhere on the card except its buttons and thumbnail starts a drag.
//  - A dedicated grip handle on the right of the card (next to Swap / Disable / Uninstall) also starts the drag.
//  - Clicking the thumbnail opens the existing Discord-style ImageLightbox preview (never starts a drag).
//  - Every slot cell is a drop target; dropping moves ONLY that mod to the target slot through ModLinkEngine.ApplySlotRemaps
//    (two-phase safe rename of cXX folders, UI .bntx portrait suffixes, per-slot audio and config.json), inside the SD write guard.
//  - If the target slot then has 2+ enabled mods, a conflict dialog offers one-click Disable for the other mod(s) or the moved mod.
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class FighterSlotDragDataV167
    {
        public string Root = "", Fighter = "", Slot = "", ModName = "", ModPath = "";
        public bool Enabled;
    }

    public static class FighterSlotsV167
    {
        public const string DragFormat = "SwitchAutoUpdater.FighterSlotDragV167";

        // Moves ONE mod of one fighter from its slot to another slot (other mods in either slot are untouched).
        public static string MoveModToSlot(string root, FighterSlotEntryV1514 e, string toSlot)
        {
            if (e == null) return "No mod selected.";
            string from = (e.Slot ?? "").ToLowerInvariant();
            string to = (toSlot ?? "").ToLowerInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(to, @"^c\d{2,3}$")) return "Invalid slot.";
            if (from == to) return "Same slot; nothing to do.";
            var mine = FighterSlotsV1514.ScanAll(root)
                .Where(x => string.Equals(x.ModPath, e.ModPath, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Fighter, e.Fighter, StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Slot.ToLowerInvariant()).ToList();
            if (mine.Contains(to)) return e.ModName + " already uses " + to + " for " + FighterSlotsV1514.DisplayName(e.Fighter) + "; not moved.";
            var r = ModLinkEngine.ApplySlotRemaps(e.ModPath, new List<SlotRemapRequest> { new SlotRemapRequest { Fighter = e.Fighter, FromSlot = from, ToSlot = to } });
            if (r != null && r.Ok)
            {
                e.Slot = to;
                return "Moved " + e.ModName + " (" + FighterSlotsV1514.DisplayName(e.Fighter) + ") from " + from + " to " + to + ".";
            }
            return "Could not move " + e.ModName + " to " + to + ": " + (r != null ? r.Error : "failed");
        }

        // Enabled mods of the fighter in the slot, re-scanned from the SD card (respects the active ARCropolis workspace).
        public static List<FighterSlotEntryV1514> EnabledInSlot(string root, string fighter, string slot)
        {
            return FighterSlotsV1514.SummarizeSlot(FighterSlotsV1514.ScanAll(root), fighter, slot).Entries.Where(x => x.Enabled).ToList();
        }
    }

    public partial class MainWindow
    {
        public const string FighterDragTooltipV167 = "Drag to move this mod to another slot (c00–c07+)";
        public const string FighterThumbTooltipV167 = "Click to preview image";
        // Self-test hooks: bypass modal dialogs.
        public static string SlotConflictChoiceForTestV167;    // "others" | "moved" | "keep" | null (show dialog)
        public static Window LastSlotConflictDialogForTestV167;
        public static int SlotConflictDialogsShownV167;

        static bool IsInsideV167(DependencyObject d, Func<DependencyObject, bool> match, DependencyObject stopAt)
        {
            while (d != null)
            {
                if (match(d)) return true;
                if (d == stopAt) return false;
                DependencyObject p = null;
                try { p = VisualTreeHelper.GetParent(d); } catch { }
                if (p == null && d is FrameworkElement) p = ((FrameworkElement)d).Parent;
                d = p;
            }
            return false;
        }

        static ImageSource ThumbImageV167(Border thumb)
        {
            var g = thumb != null ? thumb.Child as Panel : null;
            if (g == null) return null;
            foreach (var c in g.Children) { var im = c as Image; if (im != null) return im.Source; }
            return null;
        }

        // Builds the draggable card for one mod entry inside a slot cell.
        internal Border BuildFighterSlotCardV167(Window win, string root, string fighter, string slot, FighterSlotEntryV1514 e,
            Border thumb, FrameworkElement labels, FrameworkElement buttonsRow, Action<string> setStatus, Action rebuild)
        {
            var card = new Border
            {
                Tag = "FighterSlotCardV167",
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(0x60, 0x2A, 0x30, 0x40)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x41, 0x55)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 4, 0, 0),
                ToolTip = FighterDragTooltipV167
            };
            var outer = new DockPanel { LastChildFill = true };
            var grip = new TextBlock
            {
                Text = "⠿",
                FontSize = 16,
                Foreground = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xB8)),
                Cursor = Cursors.Hand,
                ToolTip = FighterDragTooltipV167,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 1, 0),
                Tag = "FighterSlotDragHandleV167"
            };
            DockPanel.SetDock(grip, Dock.Right);
            outer.Children.Add(grip);

            var stack = new StackPanel();
            var entryRow = new DockPanel();
            thumb.Cursor = Cursors.Hand;
            thumb.ToolTip = FighterThumbTooltipV167;
            ImageSource preview = ThumbImageV167(thumb);
            thumb.MouseLeftButtonDown += (s, ev) => { ev.Handled = true; };   // thumbnail never starts a drag
            thumb.MouseLeftButtonUp += (s, ev) =>
            {
                ev.Handled = true;
                try
                {
                    ImageSource src = ThumbImageV167(thumb) ?? preview;
                    if (src == null) { if (setStatus != null) setStatus(e.ModName + " has no preview image."); return; }
                    ImageLightbox.Show(win, e.ModName + " — " + FighterSlotsV1514.DisplayName(fighter) + " " + slot, "", src);
                }
                catch { }
            };
            var oldParent = thumb.Parent as Panel;
            if (oldParent != null) oldParent.Children.Remove(thumb);
            var oldDc = thumb.Parent as Decorator;
            if (oldDc != null) oldDc.Child = null;
            DockPanel.SetDock(thumb, Dock.Left);
            entryRow.Children.Add(thumb);
            foreach (var el in new FrameworkElement[] { labels, buttonsRow })
            {
                var lp = el != null ? el.Parent as Panel : null;
                if (lp != null) lp.Children.Remove(el);
                var ld = el != null ? el.Parent as Decorator : null;
                if (ld != null) ld.Child = null;
                var lc = el != null ? el.Parent as ContentControl : null;
                if (lc != null) lc.Content = null;
            }
            entryRow.Children.Add(labels);
            stack.Children.Add(entryRow);
            stack.Children.Add(buttonsRow);
            outer.Children.Add(stack);
            card.Child = outer;

            var data = new FighterSlotDragDataV167 { Root = root, Fighter = fighter, Slot = slot, ModName = e.ModName, ModPath = e.ModPath, Enabled = e.Enabled };
            Point start = new Point();
            bool armed = false;
            card.PreviewMouseLeftButtonDown += (s, ev) =>
            {
                var src = ev.OriginalSource as DependencyObject;
                bool onButton = IsInsideV167(src, d => d is System.Windows.Controls.Primitives.ButtonBase, card);
                bool onThumb = IsInsideV167(src, d => ReferenceEquals(d, thumb), card);
                armed = !onButton && !onThumb;
                start = ev.GetPosition(card);
            };
            card.PreviewMouseLeftButtonUp += (s, ev) => { armed = false; };
            card.PreviewMouseMove += (s, ev) =>
            {
                if (!armed || ev.LeftButton != MouseButtonState.Pressed) return;
                var p = ev.GetPosition(card);
                if (Math.Abs(p.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                armed = false;
                try { DragDrop.DoDragDrop(card, new DataObject(FighterSlotsV167.DragFormat, data), DragDropEffects.Move); } catch { }
                try { HideAllDropOverlaysV167(win); } catch { }   // drag ended (dropped or cancelled)
            };
            return card;
        }

        internal static void HideAllDropOverlaysV167(DependencyObject root)
        {
            if (root == null) return;
            var fe = root as FrameworkElement;
            string tag = fe != null ? fe.Tag as string : null;
            if (tag != null && tag.StartsWith("FighterSlotDropOverlayV167:", StringComparison.Ordinal)) fe.Visibility = Visibility.Collapsed;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) HideAllDropOverlaysV167(VisualTreeHelper.GetChild(root, i));
        }

        // Makes a slot cell a drop target.
        internal void AttachFighterSlotDropTargetV167(Window win, Border cell, string root, string fighter, string slot, TextBlock stateText, Action<string> setStatus, Action rebuild)
        {
            cell.AllowDrop = true;
            // v1.6.7: translucent blue "Drop here (cXX)" overlay, matching the app's blue drag-and-drop overlay style.
            var overlayText = new TextBlock
            {
                Text = "Drop here (" + slot + ")", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
            };
            var ovBg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            ovBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x9A, 0x0A, 0x26, 0x52), 0.0));
            ovBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0x10, 0x3D, 0x7A), 0.5));
            ovBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x9A, 0x0A, 0x26, 0x52), 1.0));
            var overlay = new Border
            {
                Tag = "FighterSlotDropOverlayV167:" + slot,
                Background = ovBg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x52, 0xC4, 0xFF)),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(6),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,   // never becomes the drag target itself -> no DragLeave flicker
                Child = overlayText
            };
            var existing = cell.Child;
            if (!(existing is Grid && Equals(((FrameworkElement)existing).Tag, "FighterSlotCellHostV167")))
            {
                var hostGrid = new Grid { Tag = "FighterSlotCellHostV167" };
                cell.Child = null;
                if (existing != null) hostGrid.Children.Add(existing);
                hostGrid.Children.Add(overlay);
                cell.Child = hostGrid;
            }
            Brush origBorder = cell.BorderBrush;
            Thickness origThick = cell.BorderThickness;
            var hi = new SolidColorBrush(Color.FromRgb(0x5B, 0x8C, 0xFF));
            Func<DragEventArgs, FighterSlotDragDataV167> get = ev =>
            {
                try { return ev.Data != null && ev.Data.GetDataPresent(FighterSlotsV167.DragFormat) ? ev.Data.GetData(FighterSlotsV167.DragFormat) as FighterSlotDragDataV167 : null; }
                catch { return null; }
            };
            DragEventHandler over = (s, ev) =>
            {
                var d = get(ev);
                bool ok = d != null && string.Equals(d.Fighter, fighter, StringComparison.OrdinalIgnoreCase) && !string.Equals(d.Slot, slot, StringComparison.OrdinalIgnoreCase);
                ev.Effects = ok ? DragDropEffects.Move : DragDropEffects.None;
                if (ok) { cell.BorderBrush = hi; cell.BorderThickness = new Thickness(2); overlay.Visibility = Visibility.Visible; }
                else overlay.Visibility = Visibility.Collapsed;
                ev.Handled = true;
            };
            cell.DragEnter += over;
            cell.DragOver += over;
            cell.DragLeave += (s, ev) => { cell.BorderBrush = origBorder; cell.BorderThickness = origThick; overlay.Visibility = Visibility.Collapsed; };
            cell.Drop += (s, ev) =>
            {
                cell.BorderBrush = origBorder; cell.BorderThickness = origThick;
                overlay.Visibility = Visibility.Collapsed;
                ev.Handled = true;
                var d = get(ev);
                if (d == null || string.Equals(d.Slot, slot, StringComparison.OrdinalIgnoreCase)) return;
                if (!string.Equals(d.Fighter, fighter, StringComparison.OrdinalIgnoreCase)) return;
                PerformFighterSlotDropV167(win, root, d, slot, setStatus, rebuild, true);
            };
        }

        internal string PerformFighterSlotDropV167(Window win, string root, FighterSlotDragDataV167 d, string targetSlot, Action<string> setStatus, Action rebuild, bool showDialog)
        {
            var entry = FighterSlotsV1514.ScanAll(root).FirstOrDefault(x =>
                string.Equals(x.ModPath, d.ModPath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Fighter, d.Fighter, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Slot, d.Slot, StringComparison.OrdinalIgnoreCase));
            if (entry == null) { if (setStatus != null) setStatus("The dragged mod is no longer in " + d.Slot + "."); return "missing"; }
            string msg = "";
            SdWriteGuardV162("Moving fighter slot mod", () => { msg = FighterSlotsV167.MoveModToSlot(root, entry, targetSlot); });
            if (setStatus != null) setStatus(msg);
            if (rebuild != null) rebuild();
            if (!msg.StartsWith("Moved ", StringComparison.Ordinal)) return msg;
            var enabled = FighterSlotsV167.EnabledInSlot(root, d.Fighter, targetSlot);
            bool movedEnabled = enabled.Any(x => string.Equals(x.ModPath, d.ModPath, StringComparison.OrdinalIgnoreCase));
            if (enabled.Count >= 2 && movedEnabled && showDialog)
                ShowSlotConflictDialogV167(win, root, d, targetSlot, enabled, setStatus, rebuild);
            return msg;
        }

        internal Window ShowSlotConflictDialogV167(Window owner, string root, FighterSlotDragDataV167 moved, string slot, List<FighterSlotEntryV1514> enabled, Action<string> setStatus, Action rebuild)
        {
            SlotConflictDialogsShownV167++;
            var others = enabled.Where(x => !string.Equals(x.ModPath, moved.ModPath, StringComparison.OrdinalIgnoreCase)).ToList();
            var w = new Window
            {
                Title = "Slot conflict — " + slot,
                Width = 520, SizeToContent = SizeToContent.Height, Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)), Tag = "FighterSlotConflictDialogV167",
                ResizeMode = ResizeMode.NoResize
            };
            var sp = new StackPanel { Margin = new Thickness(16) };
            var title = ToolTextV1514("⚠ Conflict (" + enabled.Count + " enabled) in " + FighterSlotsV1514.DisplayName(moved.Fighter) + " " + slot, 15, new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x4A)));
            title.FontWeight = FontWeights.Bold;
            sp.Children.Add(title);
            sp.Children.Add(ToolTextV1514("Multiple mods are enabled in slot " + slot + ": " + string.Join(", ", enabled.Select(x => x.ModName).ToArray()) + ". One of them needs to be disabled to avoid a conflict in the active ARCropolis workspace.", 12.5, Brushes.White));
            var btns = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            Action<string> apply = choice =>
            {
                if (choice == "others" || choice == "moved")
                {
                    var targets = choice == "others" ? others : enabled.Where(x => string.Equals(x.ModPath, moved.ModPath, StringComparison.OrdinalIgnoreCase)).ToList();
                    var msgs = new List<string>();
                    SdWriteGuardV162("Disabling conflicting fighter slot mod", () => { foreach (var t in targets) msgs.Add(FighterSlotsV1514.SetEnabled(t, false, root)); });
                    if (setStatus != null) setStatus(string.Join(" ", msgs.ToArray()));
                    if (rebuild != null) rebuild();
                }
                try { w.Close(); } catch { }
            };
            var bOthers = ToolBtnV1514(others.Count == 1 ? "Disable " + others[0].ModName : "Disable the other " + others.Count + " mod(s)", () => apply("others"));
            bOthers.Tag = "SlotConflictDisableOthersV167";
            var bMoved = ToolBtnV1514("Disable moved mod (" + moved.ModName + ")", () => apply("moved"));
            bMoved.Tag = "SlotConflictDisableMovedV167";
            var bKeep = ToolBtnV1514("Keep both", () => apply("keep"));
            bKeep.Tag = "SlotConflictKeepBothV167";
            btns.Children.Add(bOthers); btns.Children.Add(bMoved); btns.Children.Add(bKeep);
            sp.Children.Add(btns);
            w.Content = sp;
            LastSlotConflictDialogForTestV167 = w;
            if (SlotConflictChoiceForTestV167 != null) return w;   // tests inspect / invoke the dialog themselves
            if (owner != null && owner.IsVisible) w.ShowDialog(); else w.Show();
            return w;
        }
    }
    
    // ---------- v1.6.7: extra character slots (c08+) ----------
    public static class ExtraSlotsV167
    {
        public static readonly string[] ExtraSlotPlugins = { "libcs_manager.nro", "libone_slot_eff.nro", "libparam_config.nro", "libsmashline_hook.nro", "libcss_slot.nro", "libslot_manager.nro" };

        public static int SlotIndex(string slot)
        {
            if (string.IsNullOrEmpty(slot) || slot[0] != 'c') return -1;
            int n; return int.TryParse(slot.Substring(1), out n) ? n : -1;
        }
        public static bool IsExtra(string slot) { return SlotIndex(slot) >= 8; }
        public static string SlotName(int i) { return "c" + i.ToString("D2"); }

        // Skyline plugins that add / manage extra costume slots (enabled or temporarily disabled).
        public static List<string> DetectExtraSlotPlugins(string root)
        {
            var found = new List<string>();
            try
            {
                string contents = Path.Combine(root ?? "", "atmosphere", "contents");
                if (!Directory.Exists(contents)) return found;
                foreach (var title in Directory.GetDirectories(contents))
                {
                    string plug = Path.Combine(title, "romfs", "skyline", "plugins");
                    if (!Directory.Exists(plug)) continue;
                    foreach (var f in Directory.GetFiles(plug, "*.nro", SearchOption.AllDirectories))
                    {
                        string n = Path.GetFileName(f).ToLowerInvariant();
                        if (ExtraSlotPlugins.Contains(n) && !found.Contains(n)) found.Add(n);
                    }
                }
            }
            catch { }
            return found;
        }

        // Slots >= c08 referenced by config.json (new-dir-infos / share-to-added etc.) of a mod for a fighter,
        // even when no folder with that name exists.
        public static List<string> ConfigSlots(string modPath, string fighter)
        {
            var res = new List<string>();
            try
            {
                string cfg = Path.Combine(modPath ?? "", "config.json");
                if (!File.Exists(cfg)) return res;
                string txt = File.ReadAllText(cfg);
                foreach (Match m in Regex.Matches(txt, @"fighter[/\\]+([a-z0-9_]+)[/\\]+[^""]*?[/\\](c\d{2,3})(?=[/\\""]|$)", RegexOptions.IgnoreCase))
                {
                    if (!string.Equals(m.Groups[1].Value, fighter, StringComparison.OrdinalIgnoreCase)) continue;
                    string s = m.Groups[2].Value.ToLowerInvariant();
                    if (IsExtra(s) && !res.Contains(s)) res.Add(s);
                }
                foreach (Match m in Regex.Matches(txt, @"""(?:slot|costume)""\s*:\s*""?(c?\d{1,3})""?", RegexOptions.IgnoreCase))
                {
                    string v = m.Groups[1].Value.ToLowerInvariant();
                    int n; if (!int.TryParse(v.TrimStart('c'), out n) || n < 8) continue;
                    string s = SlotName(n);
                    if (!res.Contains(s)) res.Add(s);
                }
            }
            catch { }
            return res;
        }

        public static List<string> ExtraSlotsFor(string root, List<FighterSlotEntryV1514> all, string fighter)
        {
            var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in all ?? new List<FighterSlotEntryV1514>())
                if (string.Equals(e.Fighter, fighter, StringComparison.OrdinalIgnoreCase) && IsExtra(e.Slot)) set.Add(e.Slot.ToLowerInvariant());
            var mods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in all ?? new List<FighterSlotEntryV1514>()) mods.Add(e.ModPath);
            foreach (var baseDir in new[] { Path.Combine(root ?? "", "ultimate", "mods"), Path.Combine(root ?? "", "ultimate", "disabled_mods") })
            {
                try { if (Directory.Exists(baseDir)) foreach (var d in Directory.GetDirectories(baseDir)) mods.Add(d); } catch { }
            }
            foreach (var m in mods) foreach (var s in ConfigSlots(m, fighter)) set.Add(s);
            return set.ToList();
        }
    }
}
