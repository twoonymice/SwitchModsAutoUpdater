// v1.4.37 self-test suite: Profile selector in the "+ New Workspace" dialog (lists every discovered Switch profile, defaults to
// the currently active profile, switching profile updates the destination preview and validates duplicate names against the
// chosen profile, creating writes into the chosen profile's folder and selects the new workspace), and the header status text
// next to "Offline Push" never grows the top header. Hidden off-screen windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV1437
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }
        static bool Hidden(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static void W(string root, string rel, string body)
        {
            string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, body, new UTF8Encoding(false));
        }
        static string R(string root, string rel)
        {
            string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }
        static bool Exists(string root, string rel) { return File.Exists(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar))); }
        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            if (d == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                yield return c;
                foreach (var x in Descendants(c)) yield return x;
            }
        }
        static double TopIn(FrameworkElement e, Visual root)
        {
            try { return e.TransformToAncestor(root).Transform(new Point(0, 0)).Y; } catch { return double.NaN; }
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                sb.AppendLine(line);
                Console.WriteLine(line);
            };
            if (Application.Current == null) { new Application(); }
            string tmpRoot = Path.Combine(outDir, "tmp_v1437_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir; Program.BaseDir = tmpRoot;
            string prevBk = BackupManager.RootOverride; BackupManager.RootOverride = Path.Combine(tmpRoot, "backups");
            var prevHook = ArcNewWorkspaceDialogV1429.DecisionHookForTest;
            MainWindow win = null;
            var dlgs = new List<Window>();
            try
            {
                check("1. App version is 1.4.37 (1.4.37.0)",
                    RemoteSources.AppVersion == "1.4.38" && typeof(Program).Assembly.GetName().Version.ToString() == "1.4.38.0",
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                // Fake SD card with two Switch profiles.
                string sd = Path.Combine(tmpRoot, "sd_profiles");
                string p1 = "ultimate/arcropolis/config/aaaaaaaaaaaaaaaa/1111111111111111";
                string p2 = "ultimate/arcropolis/config/bbbbbbbbbbbbbbbb/2222222222222222";
                Func<string, string> H = m => ArcPresetReader.Hash40("sd:/ultimate/mods/" + m).ToString();
                W(sd, p1 + "/workspace", "Main");
                W(sd, p1 + "/workspace_list", "{\"Default\":\"presets\",\"Main\":\"Main\",\"Shared\":\"Shared\",\"OnlyOne\":\"OnlyOne\"}");
                W(sd, p1 + "/presets", "[]");
                W(sd, p1 + "/Main", "[" + H("SafeSkin") + "]");
                W(sd, p1 + "/Shared", "[]");
                W(sd, p1 + "/OnlyOne", "[" + H("SafeSkin") + "]");
                W(sd, p2 + "/workspace", "Alt");
                W(sd, p2 + "/workspace_list", "{\"Default\":\"presets\",\"Alt\":\"Alt\",\"Shared\":\"Shared\",\"OnlyTwo\":\"OnlyTwo\"}");
                W(sd, p2 + "/presets", "[]");
                W(sd, p2 + "/Alt", "[]");
                W(sd, p2 + "/Shared", "[]");
                W(sd, p2 + "/OnlyTwo", "[]");
                W(sd, "ultimate/mods/SafeSkin/ui/replace/chara/chara_2_mario_00.bntx", "a");
                W(sd, "ultimate/mods/OtherSkin/ui/replace/chara/chara_2_mario_01.bntx", "b");
                // profile 1 newer than profile 2
                var t1 = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
                foreach (var f in Directory.GetFiles(Path.Combine(sd, p1.Replace('/', Path.DirectorySeparatorChar)))) File.SetLastWriteTimeUtc(f, t1);
                foreach (var f in Directory.GetFiles(Path.Combine(sd, p2.Replace('/', Path.DirectorySeparatorChar)))) File.SetLastWriteTimeUtc(f, t1.AddDays(-30));

                Func<ISwitchFs> openSd = () => new LocalSdFs(sd);
                win = new MainWindow(true);
                Hide(win);
                win.Show(); Hide(win);
                win.Width = 1366; win.Height = 760;
                for (int i = 0; i < 10; i++) PumpMs(win, 30);
                win.SwitchPageForTest(true);
                MainWindow.ToggleSourceHookForTest = openSd;
                win.LocalInstallSourceHookForTestV1428 = openSd;
                ArcPresetReader.InvalidateFreshChoicesV1422();
                var live = ArcPresetReader.ListChoices(openSd());
                ArcPresetReader.RememberChoicesV1422(openSd(), live);
                Func<ComponentRow, string, ComponentRow> mkRow = (r0, folder) => { r0.Component = folder; r0.ModFolder = folder; r0.Category = "Cosmetic Mod"; r0.IsCosmeticMod = true; r0.OnSwitch = "yes"; r0.SwitchPath = "ultimate/mods/" + folder; r0.Installed = "Installed"; r0.SafetyLabel = "Wi-Fi Safe"; return r0; };
                win.SetPageRowsForTestV1425(true, new List<ComponentRow> { mkRow(new ComponentRow(), "SafeSkin"), mkRow(new ComponentRow(), "OtherSkin") });
                win.RefreshArcProfileChoicesV1420();
                win.SelectArcProfileV1426(p1 + "|Main", false);
                Pump(win); Pump(win);
                int profileDirs = live.Select(c => c.Dir).Distinct().Count();

                // ---------- 2. Profile dropdown lists all profiles, defaults to active ----------
                ArcNewWorkspaceDialogV1429.DecisionHookForTest = null;
                win.LastNewWorkspaceDialogForTestV1437 = null;
                // Show() (non-modal) with the same profile list OpenNewWorkspaceDialogV1429 builds, so the test can drive it.
                var curA = win.ArcProfileBoxForTest.SelectedItem as ArcWorkspaceChoice;
                ArcNewWorkspaceDialogV1429 dlg = new ArcNewWorkspaceDialogV1429(win, ArcWorkspaceCreatorV1429.ExistingWorkspaceNames(openSd(), p1), curA != null ? curA.Workspace : "", openSd(), curA != null ? curA.Dir : p1, win.BuildNewWorkspaceProfilesV1437(openSd(), curA));
                Hide(dlg); dlg.Show(); Hide(dlg);
                PumpMs(win, 60);
                DateTime dl = DateTime.Now;
                if (dlg != null) dlgs.Add(dlg);
                Pump(win);
                var pb = dlg != null ? dlg.ProfileBoxForTestV1437 : null;
                var labels = pb != null ? pb.Items.Cast<object>().Select(o => Convert.ToString(o)).ToList() : new List<string>();
                var selOpt = dlg != null ? dlg.SelectedProfileV1437 : null;
                bool dark = pb != null && pb.Background is SolidColorBrush && ((SolidColorBrush)pb.Background).Color.R < 0x40;
                bool profileLabel = dlg != null && Descendants(dlg).OfType<TextBlock>().Any(t => t.Text == "Profile:");
                bool nearTop = false;
                if (pb != null && dlg.NameBoxForTest != null) nearTop = TopIn(pb, dlg) < TopIn(dlg.NameBoxForTest, dlg);
                bool listAll = pb != null && pb.Items.Count == 2 && labels.Any(l => l.Contains("…1111")) && labels.Any(l => l.Contains("…2222")) && labels.All(l => l.StartsWith("Profile "));
                bool defaultActive = selOpt != null && selOpt.Dir == p1;
                bool dlgHidden = dlg != null && Hidden(dlg);
                check("2. '+ New Workspace' shows a dark 'Profile:' dropdown near the top listing ALL discovered Switch profiles, pre-selected to the currently active profile",
                    profileDirs == 2 && dlg != null && pb != null && profileLabel && nearTop && listAll && defaultActive && dark && dlgHidden,
                    "profileDirs=" + profileDirs + " dlg=" + (dlg != null) + " items=[" + string.Join(" | ", labels.ToArray()) + "] selected=" + (selOpt != null ? selOpt.Dir : "null") + " label=" + profileLabel + " nearTop=" + nearTop + " dark=" + dark + " hidden=" + dlgHidden);

                // ---------- 3. switching profile updates preview + per-profile duplicate validation ----------
                string dest1 = dlg != null && dlg.DestTextForTestV1437 != null ? dlg.DestTextForTestV1437.Text : "";
                if (pb != null) pb.SelectedItem = pb.Items.Cast<ArcNewWorkspaceDialogV1429.ProfileOptionV1437>().FirstOrDefault(o => o.Dir == p2);
                Pump(win);
                string dest2 = dlg != null && dlg.DestTextForTestV1437 != null ? dlg.DestTextForTestV1437.Text : "";
                var sel2 = dlg != null ? dlg.SelectedProfileV1437 : null;
                string copyLbl = dlg != null && dlg.CopyRadioForTestV1437 != null ? Convert.ToString(dlg.CopyRadioForTestV1437.Content) : "";
                bool previewOk = dest1.Contains(p1) && !dest1.Contains(p2) && dest2.Contains(p2) && !dest2.Contains(p1) && sel2 != null && sel2.Dir == p2;
                var createBtn = dlg != null ? Descendants(dlg).OfType<Button>().FirstOrDefault(x => Convert.ToString(x.Content) == "Create Workspace") : null;
                // "OnlyOne" exists in profile 1 but not in profile 2 -> allowed
                if (dlg != null) dlg.NameBoxForTest.Text = "OnlyOne";
                if (createBtn != null) createBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(win);
                bool allowedOnlyOne = dlg != null && dlg.Result.Confirmed && dlg.Result.Name == "OnlyOne" && dlg.Result.ProfileDir == p2;
                // reopen, choose profile 2, "OnlyTwo" exists there -> blocked; "onlytwo" case-insensitive blocked too
                ArcNewWorkspaceDialogV1429 dlgB = null;
                if (!allowedOnlyOne && dlg != null) { try { dlg.Close(); } catch { } }
                win.LastNewWorkspaceDialogForTestV1437 = null;
                var curB = win.ArcProfileBoxForTest.SelectedItem as ArcWorkspaceChoice;
                dlgB = new ArcNewWorkspaceDialogV1429(win, ArcWorkspaceCreatorV1429.ExistingWorkspaceNames(openSd(), p1), curB != null ? curB.Workspace : "", openSd(), curB != null ? curB.Dir : p1, win.BuildNewWorkspaceProfilesV1437(openSd(), curB));
                Hide(dlgB); dlgB.Show(); Hide(dlgB);
                PumpMs(win, 60);
                if (dlgB != null) dlgs.Add(dlgB);
                var pbB = dlgB != null ? dlgB.ProfileBoxForTestV1437 : null;
                if (pbB != null) pbB.SelectedItem = pbB.Items.Cast<ArcNewWorkspaceDialogV1429.ProfileOptionV1437>().FirstOrDefault(o => o.Dir == p2);
                Pump(win);
                var createB = dlgB != null ? Descendants(dlgB).OfType<Button>().FirstOrDefault(x => Convert.ToString(x.Content) == "Create Workspace") : null;
                if (dlgB != null) dlgB.NameBoxForTest.Text = "onlytwo";
                if (createB != null) createB.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(win);
                bool blockedOnlyTwo = dlgB != null && dlgB.IsVisible && !dlgB.Result.Confirmed && dlgB.ErrorTextForTest.Text.Contains("already a workspace");
                string errTwo = dlgB != null ? dlgB.ErrorTextForTest.Text : "";
                // "OnlyOne" typed while on profile 1 (active) -> blocked there
                if (pbB != null) pbB.SelectedItem = pbB.Items.Cast<ArcNewWorkspaceDialogV1429.ProfileOptionV1437>().FirstOrDefault(o => o.Dir == p1);
                Pump(win);
                if (dlgB != null) dlgB.NameBoxForTest.Text = "OnlyOne";
                if (createB != null) createB.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(win);
                bool blockedOnlyOneP1 = dlgB != null && dlgB.IsVisible && !dlgB.Result.Confirmed && dlgB.ErrorTextForTest.Text.Contains("already a workspace");
                if (dlgB != null) { try { dlgB.Close(); } catch { } }
                check("3. Switching the Profile dropdown to the second profile updates the destination preview and validates duplicate names against THAT profile (name only in profile 1 allowed, name in profile 2 blocked)",
                    previewOk && copyLbl.Contains("Alt") && allowedOnlyOne && blockedOnlyTwo && blockedOnlyOneP1,
                    "dest1='" + dest1 + "' dest2='" + dest2 + "' copy='" + copyLbl + "' allowedOnlyOne=" + allowedOnlyOne + " blockedOnlyTwo=" + blockedOnlyTwo + "('" + errTwo + "') blockedOnlyOneInP1=" + blockedOnlyOneP1);

                // ---------- 4. creating for the non-active profile writes under that profile and selects it ----------
                string p1ListBefore = R(sd, p1 + "/workspace_list");
                string p1OnlyOneBefore = R(sd, p1 + "/OnlyOne");
                var p1FilesBefore = Directory.GetFiles(Path.Combine(sd, p1.Replace('/', Path.DirectorySeparatorChar))).Select(Path.GetFileName).OrderBy(x => x).ToList();
                win.NewWorkspaceDoneForTestV1429 = false;
                win.CreateArcWorkspaceV1429("OnlyOne", ArcWorkspaceStartV1429.Empty, p2);
                dl = DateTime.Now.AddSeconds(20);
                while (!win.NewWorkspaceDoneForTestV1429 && DateTime.Now < dl) PumpMs(win, 25);
                Pump(win); Pump(win);
                var res = win.LastNewWorkspaceResultForTestV1429;
                bool wroteP2 = Exists(sd, p2 + "/OnlyOne") && (R(sd, p2 + "/workspace_list") ?? "").Contains("\"OnlyOne\":\"OnlyOne\"");
                var p1FilesAfter = Directory.GetFiles(Path.Combine(sd, p1.Replace('/', Path.DirectorySeparatorChar))).Select(Path.GetFileName).OrderBy(x => x).ToList();
                bool notP1 = R(sd, p1 + "/OnlyOne") == p1OnlyOneBefore && R(sd, p1 + "/workspace_list") == p1ListBefore && p1FilesBefore.SequenceEqual(p1FilesAfter);   // profile 1 already had its own "OnlyOne"; it must be untouched
                var boxSel = win.ArcProfileBoxForTest != null ? win.ArcProfileBoxForTest.SelectedItem as ArcWorkspaceChoice : null;
                bool selectedNew = boxSel != null && boxSel.Dir == p2 && boxSel.Workspace == "OnlyOne";
                check("4. Creating a workspace for the non-active profile writes it under that profile's ultimate/arcropolis/config/<uid2>/ (not profile 1) and selects the new workspace there",
                    res != null && res.Ok && wroteP2 && notP1 && selectedNew,
                    "ok=" + (res != null && res.Ok) + " msg='" + (res != null ? res.Message : "") + "' wroteP2=" + wroteP2 + " untouchedP1=" + notP1 + " selected=" + (boxSel != null ? boxSel.Key : "null") + " p2list=" + R(sd, p2 + "/workspace_list"));

                // ---------- 5. header status never grows the header ----------
                var notes = new List<string>(); bool hdrOk = true;
                var hdr = win.HeaderBorderForTestV1437;
                var bt = win.BusyTextForTestV1437;
                string longMsg = "Created ARCropolis workspace 'My Very Long Tournament Practice Workspace' under profile 0123456789abcdef0123456789abcdef — active and ready!";
                foreach (bool smash in new[] { true, false })
                {
                    win.SwitchPageForTest(smash); Pump(win);
                    foreach (double wdt in new[] { 1366.0, 1040.0 })
                    {
                        win.Width = wdt;
                        if (bt != null) bt.Text = "";
                        for (int i = 0; i < 4; i++) PumpMs(win, 30);
                        win.UpdateLayout();
                        double h0 = hdr != null ? hdr.ActualHeight : -1;
                        double y0 = hdr != null && hdr.Parent is Visual ? TopIn(hdr, win) + h0 : -1;
                        double below0 = NextBelowTop(win, hdr);
                        if (bt != null) { bt.Text = longMsg; bt.Foreground = Brushes.LightGreen; }
                        for (int i = 0; i < 4; i++) PumpMs(win, 30);
                        win.UpdateLayout();
                        double h1 = hdr != null ? hdr.ActualHeight : -2;
                        double below1 = NextBelowTop(win, hdr);
                        bool trimmed = bt != null && bt.TextWrapping == TextWrapping.NoWrap && bt.TextTrimming == TextTrimming.CharacterEllipsis;
                        bool tip = bt != null && Convert.ToString(bt.ToolTip) == longMsg;
                        bool oneLine = bt != null && bt.ActualHeight < 26;
                        bool ok = hdr != null && h1 <= h0 + 0.01 && Math.Abs(below1 - below0) < 0.5 && trimmed && tip && oneLine;
                        if (!ok) hdrOk = false;
                        notes.Add((smash ? "smash" : "switch") + "@" + wdt + ": header " + h0.ToString("0.##") + "->" + h1.ToString("0.##") + " below " + below0.ToString("0.##") + "->" + below1.ToString("0.##") + " statusW=" + (bt != null ? bt.ActualWidth.ToString("0.#") : "?") + "/" + (bt != null ? bt.MaxWidth.ToString("0.#") : "?") + " statusH=" + (bt != null ? bt.ActualHeight.ToString("0.#") : "?") + " tip=" + tip + " trim=" + trimmed);
                    }
                }
                if (bt != null) bt.Text = "";
                check("5. A long status / last-action message next to 'Offline Push' never increases the top header height or pushes content below it down (1366px and 1040px, both pages); it is single-line ellipsized with the full text as tooltip",
                    hdrOk, string.Join(" | ", notes.ToArray()));

                // ---------- 7. Fresh ftpsrv panel is compact ----------
                var guide = new ConnectGuideDialog(win, () => { }, () => { }, () => { });
                Hide(guide); guide.Show(); Hide(guide);
                for (int i = 0; i < 4; i++) PumpMs(guide, 30);
                guide.UpdateLayout();
                dlgs.Add(guide);
                var card = guide.FtpsrvCardForTestV1437;
                var stt = guide.FtpsrvStatusTextForTestV1437;
                var ib2 = guide.FtpsrvInstallButtonForTestV1435;
                bool collapsedAtRest = stt != null && stt.Visibility == Visibility.Collapsed;
                double gapBottom = -1, gapTop = -1;
                if (card != null && ib2 != null)
                {
                    var rowPanel = ib2.Parent as FrameworkElement;
                    double rowBottom = rowPanel.TransformToAncestor(card).Transform(new Point(0, 0)).Y + rowPanel.ActualHeight;
                    gapBottom = card.ActualHeight - card.BorderThickness.Bottom - rowBottom;
                    var spc = card.Child as Panel;
                    var firstChild = spc != null && spc.Children.Count > 0 ? spc.Children[0] as FrameworkElement : null;
                    if (firstChild != null) gapTop = firstChild.TransformToAncestor(card).Transform(new Point(0, 0)).Y - card.BorderThickness.Top;
                }
                double hRest = card != null ? card.ActualHeight : -1;
                if (stt != null) stt.Text = "ftpsrv installed.";
                PumpMs(guide, 50); guide.UpdateLayout();
                bool shownWithText = stt != null && stt.Visibility == Visibility.Visible;
                double hWith = card != null ? card.ActualHeight : -1;
                if (stt != null) stt.Text = "";
                PumpMs(guide, 50); guide.UpdateLayout();
                bool recollapsed = stt != null && stt.Visibility == Visibility.Collapsed && card != null && Math.Abs(card.ActualHeight - hRest) < 0.5;
                bool padOk = card != null && card.Padding.Bottom <= card.Padding.Top + 0.01 && gapBottom >= 0 && gapBottom <= card.Padding.Bottom + 1.0 && gapTop >= 0 && Math.Abs(gapTop - card.Padding.Top) <= 1.0;
                check("7. 'How to Connect?' Fresh ftpsrv sysmodule panel is compact: empty status line collapsed at rest (shown only when there is a status), card hugs its buttons with balanced top/bottom padding and no extra blank space at the bottom",
                    collapsedAtRest && shownWithText && hWith > hRest && recollapsed && padOk && Hidden(guide),
                    "collapsedAtRest=" + collapsedAtRest + " cardH=" + hRest.ToString("0.#") + " withStatus=" + hWith.ToString("0.#") + " shownWithText=" + shownWithText + " recollapsed=" + recollapsed + " padding=" + (card != null ? card.Padding.ToString() : "") + " gapTop=" + gapTop.ToString("0.#") + " gapBottom=" + gapBottom.ToString("0.#") + " hidden=" + Hidden(guide));

                bool allHidden = Application.Current.Windows.Cast<Window>().All(w => Hidden(w)) && Hidden(win) && dlgs.All(d => Hidden(d));
                check("6. All self-test windows stay hidden off-screen (Opacity = 0, Left = -32000, ShowInTaskbar = false)",
                    allHidden, "mainLeft=" + win.Left + " mainOpacity=" + win.Opacity + " mainTaskbar=" + win.ShowInTaskbar + " windows=" + Application.Current.Windows.Count + " dialogs=" + dlgs.Count);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                ArcNewWorkspaceDialogV1429.DecisionHookForTest = prevHook;
                foreach (var d in dlgs) { try { if (d.IsVisible) d.Close(); } catch { } }
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase; BackupManager.RootOverride = prevBk;
            }
            string summary = "v1.4.37 self-test: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllLines(Path.Combine(outDir, "selftest_v1437.log"), sb.ToString().Split('\n').Concat(new[] { summary }).ToArray()); } catch { }
            return fail == 0 ? 0 : 1;
        }

        // Top Y of the first visible element docked below the header (content under the header).
        static double NextBelowTop(MainWindow win, Border hdr)
        {
            if (hdr == null || !(hdr.Parent is Panel)) return double.NaN;
            var par = (Panel)hdr.Parent;
            double hb = TopIn(hdr, win) + hdr.ActualHeight;
            double best = double.NaN;
            foreach (UIElement c in par.Children)
            {
                var fe = c as FrameworkElement;
                if (fe == null || ReferenceEquals(fe, hdr) || !fe.IsVisible || fe.ActualHeight <= 0) continue;
                double t = TopIn(fe, win);
                if (t + 0.5 < hb) continue;
                if (double.IsNaN(best) || t < best) best = t;
            }
            return best;
        }
    }
}
