// v2.1.5: lean self-test for Check Conflicts / Sync Metadata visibility and the standalone Check Conflicts button.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static void RunArcGroupVisibilityTestsV215(Action<string, bool, string> check)
        {
            MainWindow win = null;
            string notes215 = "";
            try
            {
                win = new MainWindow(true);
                win.Show();
                win.UpdateLayout();
                if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                var arc = win.ArcGroupPanelForTestV189;
                var cc = win.CheckConflictsButtonForTestV1510;
                var sm = win.SyncMetadataBtnForTestV1430;

                win.SwitchPageForTest(true);
                win.SetArcDetectedForTestV215(false);
                win.UpdateLayout();
                bool loneVisible = cc.Visibility == Visibility.Visible && sm.Visibility == Visibility.Collapsed && arc.Visibility == Visibility.Visible;
                bool loneStandalone = win.ArcGroupStandaloneForTestV215 && arc.BorderThickness.Left == 0 && arc.Background == Brushes.Transparent;
                try { var row215 = win.ArcGroupRowForTestV189; var vis215 = new List<string>(); foreach (UIElement c215 in row215.Children) { var fe215 = c215 as FrameworkElement; if (fe215 != null && fe215.Visibility == Visibility.Visible) vis215.Add(c215.GetType().Name + ":" + Convert.ToString((c215 as ContentControl) != null ? ((ContentControl)c215).Content : "")); } notes215 = notes215 + " TMPVIS=" + string.Join("/", vis215.ToArray()) + " choices=" + (ArcPresetReader.LastChoices == null ? -1 : ArcPresetReader.LastChoices.Count) + " flag=" + win.ArcGroupStandaloneForTestV215 + " border=" + arc.BorderThickness.Left + " bgTransparent=" + (arc.Background == Brushes.Transparent); } catch (Exception ex215) { notes215 += " TMPERR=" + ex215.Message; }

                win.SetArcDetectedForTestV215(true);
                win.UpdateLayout();
                bool grouped = cc.Visibility == Visibility.Visible && sm.Visibility == Visibility.Visible
                    && !win.ArcGroupStandaloneForTestV215 && arc.BorderThickness.Left == 1;
                double groupH = arc.ActualHeight;
                var scan = win.ScanButtonForTestV1435;
                bool groupSlim = scan != null && groupH <= scan.ActualHeight + 0.5;

                win.SwitchPageForTest(false);
                win.UpdateLayout();
                bool switchHidden = cc.Visibility == Visibility.Collapsed || win.ArcGroupPanelForTestV189.Visibility == Visibility.Collapsed;

                // v2.1.5 (Eric): Row 1 order: Check -> Install from File/Folder -> Install from Link -> Browse Mods -> Switch Album / Replays -> ARCropolis group -> Smash Tools -> Ping Switch Wi-Fi.
                var bar = win.ToolbarBarForTest;
                win.SwitchPageForTest(true);
                win.UpdateLayout();
                int iCheck = bar.Children.IndexOf(win.CheckButtonForTestV1435);
                int iFile = bar.Children.IndexOf(win.InstallFromFileSmashButtonForTestV1435);
                int iLink = bar.Children.IndexOf(win.InstallModFromLinkButtonForTestV1435);
                int iBrowse = bar.Children.IndexOf(win.PopularSmashButtonForTest);
                int iAlbum = bar.Children.IndexOf(win.AlbumButtonForTestV211);
                int iArc = bar.Children.IndexOf(arc);
                int iTools = bar.Children.IndexOf(win.SmashToolsPanelForTestV190);
                int iPing = bar.Children.IndexOf(win.PingSwitchButtonForTestV214);
                bool order = iCheck >= 0 && iCheck < iFile && iFile < iLink && iLink < iBrowse && iBrowse < iAlbum && iAlbum < iArc && iArc < iTools && iTools < iPing;
                win.SwitchPageForTest(false);
                win.UpdateLayout();
                int sCheck = bar.Children.IndexOf(win.CheckButtonForTestV1435);
                int sFile = bar.Children.IndexOf(win.InstallFromFileSwitchButtonForTestV1435);
                int sLink = bar.Children.IndexOf(win.InstallFromLinkSwitchButtonForTestV1435);
                int sBrowse = bar.Children.IndexOf(win.PopularSwitchButtonForTest);
                int sAlbum = bar.Children.IndexOf(win.AlbumButtonForTestV211);
                int sPing = bar.Children.IndexOf(win.PingSwitchButtonForTestV214);
                bool switchOrder = sCheck < sFile && sFile < sLink && sLink < sBrowse && sBrowse < sAlbum && sAlbum < sPing;
                string tmp215 = notes215;
                notes215 = " order=" + order + " switchOrder=" + switchOrder + " idx=" + iCheck + "," + iFile + "," + iLink + "," + iBrowse + "," + iAlbum + "," + iArc + "," + iTools + "," + iPing;
                win.SetArcDetectedForTestV215(null);
                notes215 += tmp215;
                check("v2.1.5 ARCropolis group: Sync Metadata hidden without ARCropolis, lone Check Conflicts loses the group box, grouped when both show, group as slim as Row 2",
                    loneVisible && loneStandalone && grouped && groupSlim && switchHidden && order && switchOrder,
                    "loneVisible=" + loneVisible + " standalone=" + loneStandalone + " grouped=" + grouped + " groupH=" + groupH.ToString("0.##") + " scanH=" + (scan == null ? -1 : scan.ActualHeight).ToString("0.##") + " switchHidden=" + switchHidden + notes215);
            }
            catch (Exception ex) { check("v2.1.5 ARCropolis group visibility", false, ex.ToString()); }
            finally { if (win != null) { try { win.Close(); } catch { } } }
        }
    }
}
