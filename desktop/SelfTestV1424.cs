// v1.4.24 self-test suite: global dark ComboBox + ComboBoxItem styling (ARCropolis profile/workspace dropdown,
// Status filter, dialog ComboBoxes). Deterministic, offline, no Switch access; windows stay hidden off-screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1424
    {
        static void Pump(DispatcherObject d)
        {
            if (d == null) return;
            var frame = new DispatcherFrame();
            d.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { frame.Continue = false; }));
            Dispatcher.PushFrame(frame);
        }

        static double Lum(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }

        static bool IsDark(Brush b) { var s = b as SolidColorBrush; return s != null && s.Color.A > 200 && Lum(s.Color) < 0.25; }
        static bool IsLight(Brush b) { var s = b as SolidColorBrush; return s != null && Lum(s.Color) > 0.70; }

        static IEnumerable<T> Descendants<T>(DependencyObject d) where T : DependencyObject
        {
            if (d == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T) yield return (T)c;
                foreach (var x in Descendants<T>(c)) yield return x;
            }
        }

        class ComboReport { public bool Ok; public string Detail = ""; }

        // Checks closed box, dropdown popup and item containers of one ComboBox.
        static ComboReport Inspect(ComboBox cb, string label)
        {
            var r = new ComboReport();
            if (cb == null) { r.Detail = label + ": null"; return r; }
            cb.ApplyTemplate();
            cb.UpdateLayout();
            var toggle = Descendants<ToggleButton>(cb).FirstOrDefault();
            Border toggleBorder = null;
            if (toggle != null) { toggle.ApplyTemplate(); toggleBorder = Descendants<Border>(toggle).FirstOrDefault(); }
            bool closedDark = toggleBorder != null && IsDark(toggleBorder.Background);
            bool closedLocalOk = !(cb.Background is SolidColorBrush) || Lum(((SolidColorBrush)cb.Background).Color) < 0.25;
            var arrow = toggle != null ? Descendants<System.Windows.Shapes.Path>(toggle).FirstOrDefault() : null;
            bool arrowLight = arrow != null && IsLight(arrow.Fill);
            bool fgLight = IsLight(cb.Foreground);
            var selText = Descendants<TextBlock>(cb).FirstOrDefault();
            bool selTextLight = selText == null || IsLight(selText.Foreground);

            var popup = cb.Template != null ? cb.Template.FindName("PART_Popup", cb) as Popup : null;
            Border popupBorder = popup != null ? popup.Child as Border : null;
            bool popupDark = popupBorder != null && IsDark(popupBorder.Background);

            bool itemsDark = true, itemTextLight = true;
            int itemCount = 0;
            for (int i = 0; i < cb.Items.Count; i++)
            {
                var it = cb.ItemContainerGenerator.ContainerFromIndex(i) as ComboBoxItem;
                if (it == null) continue;
                itemCount++;
                it.ApplyTemplate();
                var bd = Descendants<Border>(it).FirstOrDefault();
                if (!(IsDark(it.Background) || (bd != null && IsDark(bd.Background)))) itemsDark = false;
                if (!IsLight(it.Foreground)) itemTextLight = false;
            }
            r.Ok = closedDark && closedLocalOk && arrowLight && fgLight && selTextLight && popupDark && itemsDark && itemTextLight;
            r.Detail = label + ": closedDark=" + closedDark + " localBgDark=" + closedLocalOk + " arrow=" + arrowLight + " fg=" + fgLight
                + " selText=" + selTextLight + " popupDark=" + popupDark + " items=" + itemCount + " itemsDark=" + itemsDark + " itemText=" + itemTextLight
                + " toggleBg=" + (toggleBorder != null ? toggleBorder.Background.ToString() : "none") + " popupBg=" + (popupBorder != null ? popupBorder.Background.ToString() : "none");
            return r;
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            string origBase = Program.BaseDir;
            Program.BaseDir = workDir;
            int pass = 0, fail = 0;
            var report = new List<string>();
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail);
                report.Add(line);
                Console.WriteLine(line);
            };

            // v1.4.24: test entry points return before Program creates the Application; mirror normal startup so
            // application-wide resources exist exactly as in the real app.
            if (Application.Current == null) { new Application(); }
            ComboThemeV1424.ApplyGlobal();

            MainWindow win = null;
            try
            {
                check("1. App version is 1.4.26 (1.4.26.0)",
                    RemoteSources.AppVersion == "1.4.36" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.36.0",
                    "AppVersion=" + RemoteSources.AppVersion + " Assembly=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                win.Show();
                Pump(win);
                bool hiddenMain = !win.ShowInTaskbar && !win.ShowActivated && win.Left == -32000 && win.Top == -32000 && win.Opacity == 0.0;
                check("2. Self-test MainWindow stays hidden off-screen", hiddenMain,
                    "taskbar=" + win.ShowInTaskbar + " L=" + win.Left + " T=" + win.Top + " op=" + win.Opacity);

                // 3. ARCropolis profile/workspace dropdown
                win.SwitchPageForTest(true);
                Pump(win);
                var arc = Descendants<ComboBox>(win).FirstOrDefault(c => (c.ToolTip as string ?? "").StartsWith("ARCropolis profile + workspace"));
                if (arc != null)
                {
                    arc.Items.Clear();
                    arc.Items.Add("Profile 1 · Workspace A");
                    arc.Items.Add("Profile 2 · Workspace B (active)");
                    arc.SelectedIndex = 0;
                    arc.Visibility = Visibility.Visible;
                    arc.IsDropDownOpen = true;
                    Pump(win);
                    arc.UpdateLayout();
                }
                var arcRep = Inspect(arc, "ARCropolis dropdown");
                if (arc != null) { arc.IsDropDownOpen = false; Pump(win); }
                check("3. ARCropolis profile/workspace dropdown: dark closed box + readable arrow + light text, dark popup and dark items with light text (never white)",
                    arc != null && arcRep.Ok, arcRep.Detail);

                // 4. Status filter dropdown still dark (regression)
                var status = Descendants<ComboBox>(win).FirstOrDefault(c => c != arc);
                var stRep = Inspect(status, "Status filter");
                check("4. Status filter dropdown keeps dark closed box, popup and items", status != null && stRep.Ok, stRep.Detail);

                // 5. Every ComboBox in the main window is dark
                var allMain = Descendants<ComboBox>(win).ToList();
                var mainReps = allMain.Select((c, i) => Inspect(c, "main#" + i)).ToList();
                check("5. Every ComboBox in the main window uses the dark template", allMain.Count >= 2 && mainReps.All(x => x.Ok),
                    "count=" + allMain.Count + " | " + string.Join(" || ", mainReps.Where(x => !x.Ok).Select(x => x.Detail).ToArray()));

                // 6. Dialog ComboBoxes (Settings) are dark, including the editable SD path box
                var settings = new SettingsWindow();
                settings.Show();
                Pump(settings);
                var dlgBoxes = Descendants<ComboBox>(settings).ToList();
                var dlgReps = dlgBoxes.Select((c, i) => Inspect(c, "settings#" + i + (c.IsEditable ? "(editable)" : ""))).ToList();
                bool settingsHidden = !settings.ShowInTaskbar && settings.Left == -32000 && settings.Opacity == 0.0;
                settings.Close();
                check("6. Settings dialog ComboBoxes (including editable) are dark with light text; dialog hidden off-screen",
                    dlgBoxes.Count >= 1 && dlgReps.All(x => x.Ok) && settingsHidden,
                    "count=" + dlgBoxes.Count + " hidden=" + settingsHidden + " | " + string.Join(" || ", dlgReps.Select(x => x.Detail).ToArray()));

                // 7. Install Mod from Link file picker (previously forced black foreground) -> dark bg + light text
                var install = new InstallModFromLinkDialog(win, null, null, false);
                install.Show();
                Pump(install);
                var instBoxes = Descendants<ComboBox>(install).ToList();
                bool noBlackFg = instBoxes.All(c => IsLight(c.Foreground));
                var instReps = instBoxes.Select((c, i) => Inspect(c, "install#" + i)).ToList();
                install.Close();
                check("7. Install Mod from Link ComboBoxes are dark with high-contrast light text (no black-on-dark)",
                    instBoxes.Count >= 1 && noBlackFg && instReps.All(x => x.Ok),
                    "count=" + instBoxes.Count + " noBlackFg=" + noBlackFg + " | " + string.Join(" || ", instReps.Where(x => !x.Ok).Select(x => x.Detail).ToArray()));

                // 8. Disabled ComboBox styling is dark muted (template has IsEnabled=False triggers)
                var probe = new ComboBox();
                probe.Items.Add("One");
                var host = new Window { Width = 300, Height = 120, Content = probe };
                UiThemeV1423.ApplyToWindow(host);
                host.Show();
                Pump(host);
                probe.IsEnabled = false;
                Pump(host);
                probe.ApplyTemplate();
                var pt = Descendants<ToggleButton>(probe).FirstOrDefault();
                var pb = pt != null ? Descendants<Border>(pt).FirstOrDefault() : null;
                var pa = pt != null ? Descendants<System.Windows.Shapes.Path>(pt).FirstOrDefault() : null;
                bool disDark = pb != null && IsDark(pb.Background);
                bool disArrowMuted = pa != null && pa.Fill is SolidColorBrush && Lum(((SolidColorBrush)pa.Fill).Color) < 0.6 && Lum(((SolidColorBrush)pa.Fill).Color) > 0.3;
                bool hostHidden = !host.ShowInTaskbar && host.Left == -32000;
                host.Close();
                check("8. Disabled ComboBox keeps a dark background with a muted (non-white) arrow; probe window hidden off-screen",
                    disDark && disArrowMuted && hostHidden,
                    "disDark=" + disDark + " arrowMuted=" + disArrowMuted + " hidden=" + hostHidden + " bg=" + (pb != null ? pb.Background.ToString() : "none"));

                // 9. Global implicit styles registered for ComboBox and ComboBoxItem
                bool appHas = Application.Current != null && Application.Current.Resources.Contains(typeof(ComboBox)) && Application.Current.Resources.Contains(typeof(ComboBoxItem));
                check("9. Global dark ComboBox + ComboBoxItem styles are registered application-wide", appHas, "appHas=" + appHas);

                // 13. Toolbar rows: vertical separation between wrapped button rows on both pages
                var gapDetails = new List<string>(); bool gapOk = true;
                foreach (bool smash in new[] { true, false })
                {
                    win.SwitchPageForTest(smash); win.Width = 1366; Pump(win); Pump(win);
                    var tb = win.ToolbarBarForTest;
                    var vis = tb == null ? new List<FrameworkElement>() : tb.Children.OfType<FrameworkElement>().Where(x => x.Visibility == Visibility.Visible).ToList();
                    // cluster items into wrapped rows by vertical overlap (items of different heights share a row)
                    var spans = vis.Select(x => { double y = x.TranslatePoint(new Point(0, 0), tb).Y; return new double[] { y, y + x.ActualHeight }; }).OrderBy(a => a[0]).ToList();
                    var rowTop = new List<double>(); var rowBot = new List<double>();
                    foreach (var a in spans)
                    {
                        if (rowTop.Count > 0 && a[0] < rowBot[rowBot.Count - 1] - 1) { rowBot[rowBot.Count - 1] = Math.Max(rowBot[rowBot.Count - 1], a[1]); continue; }
                        rowTop.Add(a[0]); rowBot.Add(a[1]);
                    }
                    var tops = rowTop;
                    double minGap = double.MaxValue;
                    for (int i = 1; i < rowTop.Count; i++) minGap = Math.Min(minGap, rowTop[i] - rowBot[i - 1]);
                    bool allMargin = vis.Count > 0 && vis.All(x => x.Margin.Bottom >= 4 && x.Margin.Bottom <= 5);
                    if (!allMargin || (tops.Count >= 2 && minGap < 4 || minGap > 6)) gapOk = false;
                    gapDetails.Add((smash ? "smash" : "switch") + " rows=" + tops.Count + " minGap=" + (minGap == double.MaxValue ? "n/a" : minGap.ToString("0.#")) + " allMargin=" + allMargin);
                }
                check("13. Top toolbar button rows have a very slight ~5px vertical separation between wrapped rows on both pages", gapOk, string.Join(" || ", gapDetails.ToArray()));

                // 10. Collapsible category header rows: soft light-blue translucent glass tint + crisp ice-white title
                var tintDetails = new List<string>();
                bool tintOk = true; int headersSeen = 0;
                foreach (bool smash in new[] { true, false })
                {
                    win.SwitchPageForTest(smash); Pump(win);
                    var rows = smash
                        ? new List<ComponentRow> { new ComponentRow { Component = "Skin A", Category = "Cosmetic Mod" }, new ComponentRow { Component = "Plugin X", Category = "Smash Plugin" } }
                        : new List<ComponentRow> { new ComponentRow { Component = "sys-a", Category = "Sysmodule" }, new ComponentRow { Component = "hb-a.nro", Category = "Homebrew App" } };
                    win.SetRowsForTest(rows); Pump(win); Pump(win);
                    foreach (var gi in win.GroupItemsForTest())
                    {
                        var hdr = Descendants<Border>(gi).FirstOrDefault(b => Equals(b.Tag, "CategoryHeaderV1420"));
                        if (hdr == null) continue;
                        headersSeen++;
                        var bg = hdr.Background as SolidColorBrush; var bb = hdr.BorderBrush as SolidColorBrush;
                        bool bgOk = bg != null && bg.Color == Color.FromArgb(0x2E, 0x7D, 0xC3, 0xFF);
                        bool borderOk = bb != null && bb.Color == Color.FromArgb(0x5F, 0x91, 0xD2, 0xFF) && hdr.BorderThickness.Left >= 1;
                        var title = Descendants<TextBlock>(hdr).FirstOrDefault(tb => tb.Tag == null && (tb.Text ?? "").Length > 0 && !(tb.Text ?? "").StartsWith("("));
                        bool titleOk = title != null && title.Foreground is SolidColorBrush && Lum(((SolidColorBrush)title.Foreground).Color) > 0.85;
                        if (!(bgOk && borderOk && titleOk)) tintOk = false;
                        tintDetails.Add((smash ? "smash/" : "switch/") + (bg != null ? bg.Color.ToString() : "none") + " border=" + (bb != null ? bb.Color.ToString() : "none") + " title=" + (title != null ? title.Foreground.ToString() : "none"));
                    }
                }
                check("10. Collapsible category header rows use the soft light-blue translucent glass tint (#2E7DC3FF) with a subtle light-blue border (#5F91D2FF) and crisp ice-white title text, on both pages",
                    tintOk && headersSeen >= 2, "headers=" + headersSeen + " | " + string.Join(" || ", tintDetails.ToArray()));

                // 11. ARCropolis dropdown always has a visible selection with a non-empty label
                win.SwitchPageForTest(true); Pump(win);
                var savedChoices = ArcPresetReader.LastChoices; string savedSel = ArcPresetReader.LastSelectedKey; string savedKey = ArcPresetReader.SelectedChoiceKey;
                ArcPresetReader.SelectedChoiceKey = null;
                var old1 = new ArcWorkspaceChoice { Dir = "ultimate/arcropolis/config/1", UidTail = "0001", Workspace = "default", ProfileRank = 2, IsActiveWorkspace = true, HasPresetFile = true, Modified = new DateTime(2026, 1, 1) };
                var new1 = new ArcWorkspaceChoice { Dir = "ultimate/arcropolis/config/2", UidTail = "0002", Workspace = "main", ProfileRank = 1, IsActiveWorkspace = true, HasPresetFile = true, Modified = new DateTime(2026, 12, 1) };
                var new2 = new ArcWorkspaceChoice { Dir = "ultimate/arcropolis/config/2", UidTail = "0002", Workspace = "alt", ProfileRank = 1, IsActiveWorkspace = false, HasPresetFile = true, Modified = new DateTime(2026, 12, 1) };
                ArcPresetReader.LastChoices = new List<ArcWorkspaceChoice> { old1, new1, new2 };
                ArcPresetReader.LastSelectedKey = "";   // simulate nothing selected yet
                win.RefreshArcProfileChoicesV1420();
                Pump(win);
                var ab = win.ArcProfileBoxForTest;
                ab.ApplyTemplate(); ab.UpdateLayout(); Pump(win);
                var selChoice = ab.SelectedItem as ArcWorkspaceChoice;
                string shown = "";
                var pres = Descendants<ContentPresenter>(ab).FirstOrDefault(cp => cp.Name == "sel");
                if (pres != null)
                {
                    var tb = Descendants<TextBlock>(pres).FirstOrDefault();
                    shown = tb != null ? tb.Text : (pres.Content != null ? pres.Content.ToString() : "");
                }
                bool selOk = ab.SelectedIndex >= 0 && selChoice == new1;
                bool labelOk = !string.IsNullOrEmpty(shown) && shown.Contains("(Latest)");
                bool shownLight = true;
                if (pres != null) { var tb2 = Descendants<TextBlock>(pres).FirstOrDefault(); if (tb2 != null) shownLight = IsLight(tb2.Foreground); }
                // saved override still wins
                ArcPresetReader.SelectedChoiceKey = old1.Key; ArcPresetReader.LastSelectedKey = old1.Key;
                win.RefreshArcProfileChoicesV1420(); Pump(win);
                bool savedWins = ab.SelectedItem == old1;
                ArcPresetReader.LastChoices = savedChoices; ArcPresetReader.LastSelectedKey = savedSel; ArcPresetReader.SelectedChoiceKey = savedKey;
                check("11. ARCropolis dropdown auto-selects the newest profile's active workspace (labelled '(Latest)') when nothing is saved, SelectedIndex >= 0, the closed box shows a non-empty light label, and a saved choice still wins",
                    selOk && labelOk && shownLight && savedWins,
                    "idx=" + ab.SelectedIndex + " sel=" + (selChoice != null ? selChoice.DisplayLabelV1424 : "null") + " shown='" + shown + "' light=" + shownLight + " savedWins=" + savedWins);

                // 12. Disabled ARCropolis Smash mods keep their real compatibility in the Compatibility column
                var disRow = new ComponentRow { Component = "Disabled Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/disabled_skin", ModFolder = "disabled_skin", Compat = "SSBU 13.0.5 (ARCropolis)", Status = "Up to date (GameBanana)", StatusKind = "ok", Installed = "Installed" };
                var staleRow = new ComponentRow { Component = "Stale Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/stale_skin", ModFolder = "stale_skin", Compat = "Disabled in ARCropolis (selected profile/workspace) — click Enable to turn it back on" };
                var enRow = new ComponentRow { Component = "Enabled Skin", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/enabled_skin", ModFolder = "enabled_skin", Compat = "SSBU 13.0.5 (ARCropolis)" };
                var prevState = ModConflictDetector.Cache.ArcState;
                var arcSt = new ArcEnabledState { HasPreset = true, PresetRelV1422 = "ultimate/arcropolis/config/2/3/preset.json" };
                arcSt.EnabledHashes.Add(ArcPresetReader.Hash40("sd:/ultimate/mods/enabled_skin"));
                ModConflictDetector.Cache.ArcState = arcSt;
                ArcPresetToggleV1422.ApplyToRows(new[] { disRow, staleRow, enRow });
                ModConflictDetector.Cache.ArcState = prevState;
                bool disMarked = disRow.IsDisabled && staleRow.IsDisabled && !enRow.IsDisabled;
                bool compatKept = disRow.Compat == "SSBU 13.0.5 (ARCropolis)"
                    && (staleRow.Compat ?? "").IndexOf("Disabled in ARCropolis", StringComparison.OrdinalIgnoreCase) < 0
                    && !string.IsNullOrEmpty(staleRow.Compat)
                    && enRow.Compat == "SSBU 13.0.5 (ARCropolis)";
                disRow.Installed = "Disabled"; staleRow.Installed = "v2.1";
                var folderDisabled = new ComponentRow { Component = "Folder Disabled", Installed = "disabled", IsDisabled = true };
                bool installedOk = disRow.Installed == "Installed" && staleRow.Installed == "v2.1" && folderDisabled.Installed == "Installed";
                var legacyRow = new ComponentRow { Component = "Legacy Off", Category = "Cosmetic Mod", IsCosmeticMod = true, SwitchPath = "ultimate/disabled_mods/legacy_off", ModFolder = "legacy_off", IsDisabled = true, Installed = "Disabled", Status = "Disabled", StatusKind = "none", Compat = "SSBU 13.0.5 (ARCropolis)" };
                ArcPresetToggleV1422.ApplyToRows(new[] { legacyRow });
                bool statusKept = disRow.Status == "Up to date (GameBanana)" && disRow.StatusKind == "ok"
                    && !(staleRow.Status ?? "").Equals("Disabled", StringComparison.OrdinalIgnoreCase)
                    && legacyRow.Status != "Disabled" && legacyRow.Installed == "Installed" && legacyRow.IsDisabled && DisableToggle.IsDisabledRow(legacyRow);
                bool toggleShowsEnable = DisableToggle.IsDisabledRow(disRow) && disRow.DisableToggleText == "Enable";
                check("12. Smash mods disabled in ARCropolis stay marked Disabled (Status/Toggle) but the Compatibility column keeps the real compatibility, never 'Disabled in ARCropolis'; the Installed column never shows 'Disabled' (shows 'Installed' or the known version); Status keeps its normal value (not 'Disabled') while the Toggle column shows Enable",
                    disMarked && compatKept && installedOk && statusKept && toggleShowsEnable,
                    "disMarked=" + disMarked + " dis='" + disRow.Compat + "' stale='" + staleRow.Compat + "' en='" + enRow.Compat + "' status='" + disRow.Status + "' installedOk=" + installedOk + " statusKept=" + statusKept + " toggleEnable=" + toggleShowsEnable + " legacy='" + legacyRow.Status + "'/'" + legacyRow.Installed + "' installed='" + disRow.Installed + "'/'" + staleRow.Installed + "'/'" + folderDisabled.Installed + "'");
            }

            catch (Exception ex)
            {
                check("Unhandled exception in SelfTestV1424", false, ex.ToString());
            }
            finally
            {
                if (win != null) { try { win.Close(); } catch { } }
                Program.BaseDir = origBase;
            }
            Console.WriteLine("SelfTestV1424 summary: " + pass + " passed, " + fail + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "selftest_v1424.log"), report.ToArray());
            return fail == 0 ? 0 : 1;
        }
    }
}
