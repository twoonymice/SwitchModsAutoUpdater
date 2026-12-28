// v1.8.10 (NSM-25): one coherent Update / Link Source button in the same slot of the
// Details view (Update column) and the Gallery view (every mod card and the mod menu).
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public enum RowActionStateV1810
    {
        LinkSource,        // unsourced cosmetic / unlinked row -> clickable "Link Source"
        Install,           // not installed, source known -> bright active "Install"
        UpdateAvailable,   // update available -> bright active "Update"
        UpToDate,          // confirmed up to date with a source -> grayed, still clickable "Update"
        Unconfirmed        // offline / failed / not checked yet -> plain "Update", never claims up to date
    }

    public static class RowActionV1810
    {
        public static bool IsNotInstalled(ComponentRow r)
        {
            if (r == null) return false;
            string inst = (r.Installed ?? "").Trim();
            if (inst.StartsWith("not installed", StringComparison.OrdinalIgnoreCase)) return true;
            if ((r.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase) && (inst.Length == 0 || inst == "—" || inst == "-")) return true;
            return false;
        }

        public static RowActionStateV1810 StateOf(ComponentRow r)
        {
            if (r == null) return RowActionStateV1810.Unconfirmed;
            if (r.ShowLinkSource) return RowActionStateV1810.LinkSource;
            if (IsNotInstalled(r)) return RowActionStateV1810.Install;
            string k = r.StatusKind ?? "";
            if (k == "update") return RowActionStateV1810.UpdateAvailable;
            if (k == "ok") return RowActionStateV1810.UpToDate;
            return RowActionStateV1810.Unconfirmed;
        }

        public static string LabelOf(ComponentRow r)
        {
            RowActionStateV1810 s = StateOf(r);
            if (s == RowActionStateV1810.LinkSource) return "Link Source";
            if (s == RowActionStateV1810.Install) return "Install";
            return "Update";
        }

        // Gallery button color kind (ApplyRowButtonColorsV1784).
        public static string KindOf(ComponentRow r)
        {
            RowActionStateV1810 s = StateOf(r);
            if (s == RowActionStateV1810.LinkSource) return "link";
            if (s == RowActionStateV1810.Install || s == RowActionStateV1810.UpdateAvailable) return "update";
            if (s == RowActionStateV1810.UpToDate) return "uptodate";
            return "default";
        }

        public static bool OpensUpToDatePrompt(ComponentRow r)
        {
            return StateOf(r) == RowActionStateV1810.UpToDate;
        }

        // Change Source is offered for linkable cosmetic mods only; built-in essentials and
        // plugins with hardcoded repos do not get it.
        public static bool OffersChangeSource(ComponentRow r)
        {
            return r != null && r.IsCosmeticMod && !r.ShowLinkSource;
        }

        public static bool HasRevertTarget(ComponentRow r)
        {
            if (r == null) return false;
            try { return RevertEngineV1727.LocalFor(r.Component ?? "").Count > 0; }
            catch { return false; }
        }

        public static string CurrentVersionText(ComponentRow r)
        {
            if (r == null) return "unknown";
            string inst = (r.Installed ?? "").Trim();
            if (inst.Length == 0 || inst == "—") inst = (r.Latest ?? "").Trim();
            return inst.Length == 0 ? "unknown" : inst;
        }
    }

    // "Already up to date" prompt. Choice: "ok", "push", "folder", "revert", "source".
    public class AlreadyUpToDateDialogV1810 : Window
    {
        public string Choice = "ok";
        public readonly List<string> ButtonLabels = new List<string>();
        public string MessageText = "";

        public AlreadyUpToDateDialogV1810(Window owner, ComponentRow r, bool folderExists, bool revertExists, bool changeSource)
        {
            Title = "Already up to date";
            if (owner != null && owner.IsVisible) Owner = owner;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1F, 0x2A));
            var root = new StackPanel { Margin = new Thickness(20, 16, 20, 16), MinWidth = 380, MaxWidth = 620 };
            string name = r != null ? (r.Component ?? "") : "";
            MessageText = name + " is already up to date.\nCurrent version: " + RowActionV1810.CurrentVersionText(r);
            root.Children.Add(new TextBlock
            {
                Text = name + " is already up to date.",
                Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            root.Children.Add(new TextBlock
            {
                Text = "Current version: " + RowActionV1810.CurrentVersionText(r),
                Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC0, 0xD0)), FontSize = 12.5,
                Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap
            });
            var row = new WrapPanel();
            row.Children.Add(MakeBtn("OK", true, "ok"));
            row.Children.Add(MakeBtn("Reinstall / Push Anyway", false, "push"));
            if (folderExists) row.Children.Add(MakeBtn("Open File Location", false, "folder"));
            if (revertExists) row.Children.Add(MakeBtn("Revert", false, "revert"));
            if (changeSource) row.Children.Add(MakeBtn("Change Source", false, "source"));
            root.Children.Add(row);
            Content = root;
        }

        Button MakeBtn(string label, bool primary, string choice)
        {
            ButtonLabels.Add(label);
            var b = new Button
            {
                Content = label, Margin = new Thickness(0, 0, 8, 6), Padding = new Thickness(12, 5, 12, 5),
                Foreground = Brushes.White, Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(primary ? Color.FromRgb(0x2B, 0x5D, 0xB8) : Color.FromRgb(0x27, 0x2D, 0x3A)),
                BorderBrush = new SolidColorBrush(primary ? Color.FromRgb(0x4C, 0x8D, 0xFF) : Color.FromRgb(0x3D, 0x47, 0x5C)),
                BorderThickness = new Thickness(1)
            };
            string c = choice;
            b.Click += (s, e) => { Choice = c; try { DialogResult = true; } catch { Close(); } };
            if (choice == "ok") { b.IsDefault = true; b.IsCancel = true; }
            return b;
        }
    }
}
