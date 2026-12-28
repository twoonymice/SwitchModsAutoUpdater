// v2.1.4: lean self-tests for the Utilities layout polish and collapsible Utilities section.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class SelfTestV200
    {
        static Rect RectInV214(FrameworkElement e, Window w)
        {
            if (e == null) return Rect.Empty;
            Point p = e.TranslatePoint(new Point(0, 0), w);
            return new Rect(p.X, p.Y, e.ActualWidth, e.ActualHeight);
        }

        static bool NearV214(double a, double b)
        {
            return Math.Abs(a - b) < 0.5;
        }

        static void RunUtilitiesLayoutTestsV214(Action<string, bool, string> check)
        {
            MainWindow win = null;
            bool wasEmu = EmulatorModeV200.On;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v214_" + Guid.NewGuid().ToString("N"));
            string prevPrefs = UiPrefsV166.OverridePathForTest;
            try
            {
                Directory.CreateDirectory(tmp);
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");

                win = new MainWindow(true);
                win.Width = 1366 / 1.25; win.Height = 768 / 1.25;
                win.Show();
                win.UpdateLayout();

                bool defaultExpanded = !win.UtilitiesMinimizedForTestV214
                    && win.UtilitiesExpandedForTestV214 != null && win.UtilitiesExpandedForTestV214.Visibility == Visibility.Visible
                    && win.ShowUtilitiesButtonForTestV214 != null && win.ShowUtilitiesButtonForTestV214.Visibility == Visibility.Collapsed;

                int combos = 0, shiftOk = 0, rowOk = 0, minOk = 0;
                string notes = "";
                double freedExpanded = -1, freedMinimized = -1;
                for (int mode = 0; mode < 2; mode++)
                {
                    if (mode == 1)
                    {
                        string sd = Path.Combine(tmp, "sdmc");
                        string mods = Path.Combine(sd, "ultimate", "mods");
                        Directory.CreateDirectory(mods);
                        var t = new EmulatorTargetV200 { Name = "Eden", Family = "yuzu", SdRoot = sd, ModsRoot = mods, DataRoot = tmp };
                        win.EnterEmulatorModeV200(t);
                    }
                    else if (EmulatorModeV200.On) win.EnterHardwareModeV200();
                    bool modeOk = (mode == 1) == EmulatorModeV200.On;
                    foreach (bool smash in new[] { false, true })
                    {
                        win.SwitchPageForTest(smash);
                        win.SetUtilitiesMinimizedForTestV214(false, false);
                        win.SetBusyForTestV213(false, null);
                        win.UpdateLayout();
                        combos++;
                        string tag = (mode == 1 ? "emu" : "hw") + (smash ? "/smash" : "/switch");

                        // (a) busy / disabled state: 0px shift
                        Rect s0 = RectInV214(win.SearchBarForTestV213, win);
                        Rect l0 = RectInV214(win.ListHostForTestV213, win);
                        Rect u0 = RectInV214(win.UtilitiesShellForTestV214, win);
                        win.SetBusyForTestV213(true, "Installing Test Mod");
                        win.UpdateLayout();
                        Rect s1 = RectInV214(win.SearchBarForTestV213, win);
                        Rect l1 = RectInV214(win.ListHostForTestV213, win);
                        Rect u1 = RectInV214(win.UtilitiesShellForTestV214, win);
                        int disabledCount = 0;
                        foreach (Button b in win.ToolbarButtonsForTestV1435)
                        {
                            if (b == null || !b.IsEnabled && b.Visibility == Visibility.Visible && b.ActualHeight > 0) disabledCount++;
                        }
                        bool busyShiftFree = NearV214(s0.Y, s1.Y) && NearV214(s0.Height, s1.Height) && NearV214(l0.Y, l1.Y)
                            && NearV214(l0.Height, l1.Height) && NearV214(u0.Height, u1.Height);
                        win.SetBusyForTestV213(false, null);
                        win.UpdateLayout();
                        Rect s2 = RectInV214(win.SearchBarForTestV213, win);
                        Rect l2 = RectInV214(win.ListHostForTestV213, win);
                        busyShiftFree = busyShiftFree && NearV214(s0.Y, s2.Y) && NearV214(l0.Y, l2.Y) && NearV214(l0.Height, l2.Height);
                        if (busyShiftFree && modeOk && disabledCount > 0) shiftOk++;

                        // (b) moved list-controls row directly below the search bar, above the mod list
                        Rect sb = RectInV214(win.SearchBarForTestV213, win);
                        Rect row = RectInV214(win.ListControlsRowForTestV214, win);
                        Rect list = RectInV214(win.ListHostForTestV213, win);
                        bool inRow = win.FilterBarForTestV214 != null && win.ListControlsRowForTestV214 != null
                            && win.FilterBarForTestV214.IsDescendantOf(win.ListControlsRowForTestV214)
                            && !win.ToolbarBarForTest.Children.Contains(win.FilterBarForTestV214);
                        bool placed = row.Top >= sb.Bottom - 0.5 && row.Top <= sb.Bottom + 6 && list.Top >= row.Bottom - 0.5 && list.Top <= row.Bottom + 6
                            && win.FilterBarForTestV214.ActualWidth > 0 && row.Height > 0;

                        // (c) minimize / expand
                        Rect hb = RectInV214(win.HideUtilitiesButtonForTestV214, win);
                        Rect us = RectInV214(win.UtilitiesShellForTestV214, win);
                        bool hideTopRight = win.HideUtilitiesButtonForTestV214.Visibility == Visibility.Visible && hb.Width > 0
                            && hb.Top <= us.Top + 2 && hb.Right >= us.Right - 2 && hb.Right <= us.Right + 0.5;
                        notes += " hideTopRight=" + hideTopRight + " hide=" + hb.Top.ToString("0.#") + "/" + hb.Right.ToString("0.#") + " shell=" + us.Top.ToString("0.#") + "/" + us.Right.ToString("0.#");
                        double shellExpanded = win.UtilitiesShellForTestV214.ActualHeight;
                        double listExpanded = list.Height;
                        win.HideUtilitiesButtonForTestV214.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        win.UpdateLayout();
                        Rect rowM = RectInV214(win.ListControlsRowForTestV214, win);
                        Rect sbM = RectInV214(win.SearchBarForTestV213, win);
                        Rect listM = RectInV214(win.ListHostForTestV213, win);
                        double shellMin = win.UtilitiesShellForTestV214.ActualHeight;
                        bool minimized = win.UtilitiesMinimizedForTestV214
                            && win.UtilitiesExpandedForTestV214.Visibility == Visibility.Collapsed
                            && win.ShowUtilitiesButtonForTestV214.Visibility == Visibility.Visible
                            && win.ShowUtilitiesButtonForTestV214.ActualWidth >= win.UtilitiesShellForTestV214.ActualWidth - 4
                            && shellMin < shellExpanded - 10
                            && listM.Height > listExpanded + 10;
                        bool rowStaysVisible = win.ListControlsRowForTestV214.Visibility == Visibility.Visible && rowM.Height > 0
                            && win.FilterBarForTestV214.Visibility == Visibility.Visible && win.FilterBarForTestV214.ActualWidth > 0
                            && rowM.Top >= sbM.Bottom - 0.5 && listM.Top >= rowM.Bottom - 0.5;
                        bool savedMin = UiPrefsV166.UtilitiesMinimizedV214;
                        win.ShowUtilitiesButtonForTestV214.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        win.UpdateLayout();
                        bool expanded = !win.UtilitiesMinimizedForTestV214
                            && win.UtilitiesExpandedForTestV214.Visibility == Visibility.Visible
                            && win.ShowUtilitiesButtonForTestV214.Visibility == Visibility.Collapsed
                            && NearV214(win.UtilitiesShellForTestV214.ActualHeight, shellExpanded)
                            && NearV214(win.ListHostForTestV213.ActualHeight, listExpanded);
                        bool savedExp = !UiPrefsV166.UtilitiesMinimizedV214;
                        if (inRow && placed && rowStaysVisible && modeOk) rowOk++;
                        if (minimized && expanded && savedMin && savedExp && modeOk && hideTopRight) minOk++;
                        if (mode == 0 && !smash)
                        {
                            freedExpanded = shellExpanded;
                            freedMinimized = shellMin;
                        }
                        notes += " [" + tag + " mode=" + modeOk + " busyShiftFree=" + busyShiftFree + " disabled=" + disabledCount
                            + " sY=" + s0.Y.ToString("0.#") + "/" + s1.Y.ToString("0.#") + "/" + s2.Y.ToString("0.#")
                            + " lY=" + l0.Y.ToString("0.#") + "/" + l1.Y.ToString("0.#") + " lH=" + l0.Height.ToString("0.#") + "/" + l1.Height.ToString("0.#")
                            + " uH=" + u0.Height.ToString("0.#") + "/" + u1.Height.ToString("0.#")
                            + " inRow=" + inRow + " placed=" + placed + " sb=" + sb.Top.ToString("0.#") + "+" + sb.Height.ToString("0.#")
                            + " row=" + row.Top.ToString("0.#") + "+" + row.Height.ToString("0.#") + " list=" + list.Top.ToString("0.#")
                            + " rowStays=" + rowStaysVisible + " min=" + minimized + " exp=" + expanded + " saved=" + savedMin + "/" + savedExp
                            + " shell=" + shellExpanded.ToString("0.#") + "->" + shellMin.ToString("0.#")
                            + " listH=" + listExpanded.ToString("0.#") + "->" + listM.Height.ToString("0.#") + "]";
                    }
                }

                // persistence across a restart: minimized saved -> new window starts minimized; expanded saved -> starts expanded
                win.SetUtilitiesMinimizedForTestV214(true, true);
                win.Close();
                win = new MainWindow(true);
                win.Show();
                win.UpdateLayout();
                bool restartMin = win.UtilitiesMinimizedForTestV214 && win.ShowUtilitiesButtonForTestV214.Visibility == Visibility.Visible
                    && win.UtilitiesExpandedForTestV214.Visibility == Visibility.Collapsed;
                win.SetUtilitiesMinimizedForTestV214(false, true);
                win.Close();
                win = new MainWindow(true);
                win.Show();
                win.UpdateLayout();
                bool restartExp = !win.UtilitiesMinimizedForTestV214 && win.UtilitiesExpandedForTestV214.Visibility == Visibility.Visible;

                check("v2.1.4 utilities: busy/disabled state causes 0px shift of the search bar and mod list (Switch/Smash, Hardware/Emulator)",
                    combos == 4 && shiftOk == 4, "combos=" + combos + " ok=" + shiftOk + notes);
                check("v2.1.4 utilities: section filter row sits directly below the search bar and stays visible when Utilities is minimized",
                    combos == 4 && rowOk == 4, "ok=" + rowOk + notes);
                check("v2.1.4 utilities: Minimize / Show Utilities toggles cleanly, frees mod-list room, remembers the choice (default expanded)",
                    combos == 4 && minOk == 4 && defaultExpanded && restartMin && restartExp,
                    "ok=" + minOk + " defaultExpanded=" + defaultExpanded + " restartMin=" + restartMin + " restartExp=" + restartExp
                    + " hwSwitchShell=" + freedExpanded.ToString("0.#") + "->" + freedMinimized.ToString("0.#") + notes);
            }
            catch (Exception ex) { check("v2.1.4 utilities layout", false, ex.ToString()); }
            finally
            {
                if (win != null)
                {
                    try { if (!wasEmu && EmulatorModeV200.On) win.EnterHardwareModeV200(); } catch { }
                    try { win.Close(); } catch { }
                }
                UiPrefsV166.OverridePathForTest = prevPrefs;
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
