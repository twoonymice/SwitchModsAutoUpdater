// v2.1.5 (Eric): ARCropolis group visibility polish.
//  - Check Conflicts stays visible on the Smash Mods page, and also whenever Smash mods exist (even on the Switch Mods page).
//  - Sync Metadata is hidden when neither ARCropolis (libarcropolis.nro) nor any ARCropolis workspace folder
//    (ultimate/arcropolis/...) is detected.
//  - When Sync Metadata is hidden and Check Conflicts is the only visible item in the ARCropolis group, the outer group
//    box (background, border, padding) is dropped so Check Conflicts renders as a clean standalone button. When the group
//    holds more than one visible item, they stay neatly grouped inside the box.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        bool arcGroupStandaloneV215;
        Brush arcGroupBackSavedV215, arcGroupEdgeSavedV215;
        Thickness arcGroupPadSavedV215, arcGroupBorderSavedV215;
        bool? arcDetectedOverrideForTestV215;
        public bool ArcGroupStandaloneForTestV215 { get { return arcGroupStandaloneV215; } }
        public void SetArcDetectedForTestV215(bool? v) { arcDetectedOverrideForTestV215 = v; ApplyArcGroupVisibilityV215(); }

        static bool RowMentionsV215(ComponentRow r, string needle)
        {
            if (r == null) return false;
            string p = (r.SwitchPath ?? "") + "|" + (r.ModFolder ?? "");
            return p.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        bool SmashModsExistV215()
        {
            if (smashRows.Count > 0) return true;
            foreach (var r in allRows)
            {
                string c = r.Category ?? "";
                if (r.IsCosmeticMod || c.StartsWith("Smash", StringComparison.OrdinalIgnoreCase) || c.IndexOf("Cosmetic", StringComparison.OrdinalIgnoreCase) >= 0 || c.IndexOf("Moveset", StringComparison.OrdinalIgnoreCase) >= 0 || c.IndexOf("Stage", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        bool ArcropolisDetectedV215()
        {
            if (arcDetectedOverrideForTestV215.HasValue) return arcDetectedOverrideForTestV215.Value;
            if (ArcPresetReader.LastChoices != null && ArcPresetReader.LastChoices.Count > 0) return true;
            if (arcProfileBoxV1420 != null && arcProfileBoxV1420.Items.Count > 0) return true;
            var lists = new List<ComponentRow>[] { smashRows, switchRows, allRows };
            foreach (var list in lists)
                foreach (var r in list)
                    if (RowMentionsV215(r, "libarcropolis") || RowMentionsV215(r, "arcropolis/") || RowMentionsV215(r, "arcropolis\\"))
                        return true;
            return false;
        }

        internal void ApplyArcGroupVisibilityV215()
        {
            if (arcGroupPanelV189 == null || checkConflictsBtn == null) return;
            bool smashPage = activePage == AppPage.Smash;
            bool conflicts = smashPage || SmashModsExistV215();
            checkConflictsBtn.Visibility = conflicts ? Visibility.Visible : Visibility.Collapsed;
            if (syncMetadataBtnV1430 != null)
                syncMetadataBtnV1430.Visibility = smashPage && ArcropolisDetectedV215() ? Visibility.Visible : Visibility.Collapsed;

            bool any = false;
            int visibleItems = 0;
            foreach (UIElement c in arcGroupRowV189.Children)
            {
                var fe = c as FrameworkElement;
                if (fe == null || fe.Visibility != Visibility.Visible) continue;
                any = true;
                visibleItems++;
            }
            bool showGroup = any && (smashPage || conflicts);
            arcGroupPanelV189.Visibility = showGroup ? Visibility.Visible : Visibility.Collapsed;

            bool standalone = showGroup && visibleItems == 1 && checkConflictsBtn.Visibility == Visibility.Visible
                && (syncMetadataBtnV1430 == null || syncMetadataBtnV1430.Visibility != Visibility.Visible);
            SetArcGroupStandaloneV215(standalone);
        }

        void SetArcGroupStandaloneV215(bool standalone)
        {
            if (arcGroupPanelV189 == null || standalone == arcGroupStandaloneV215) return;
            if (standalone)
            {
                arcGroupBackSavedV215 = arcGroupPanelV189.Background;
                arcGroupEdgeSavedV215 = arcGroupPanelV189.BorderBrush;
                arcGroupPadSavedV215 = arcGroupPanelV189.Padding;
                arcGroupBorderSavedV215 = arcGroupPanelV189.BorderThickness;
                arcGroupPanelV189.Background = Brushes.Transparent;
                arcGroupPanelV189.BorderBrush = Brushes.Transparent;
                arcGroupPanelV189.BorderThickness = new Thickness(0);
                arcGroupPanelV189.Padding = new Thickness(0);
                checkConflictsBtn.Margin = new Thickness(0, 0, 0, 0);
            }
            else
            {
                arcGroupPanelV189.Background = arcGroupBackSavedV215;
                arcGroupPanelV189.BorderBrush = arcGroupEdgeSavedV215;
                arcGroupPanelV189.BorderThickness = arcGroupBorderSavedV215;
                arcGroupPanelV189.Padding = arcGroupPadSavedV215;
                checkConflictsBtn.Margin = new Thickness(2, 0, 2, 0);
            }
            arcGroupStandaloneV215 = standalone;
        }
    }
}
