// v2.2.16: lean self-tests for the dialog sizing regression fix, centered blurred backgrounds and the Switch page button wording.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2216
    {
        static void Idle(Window w)
        {
            w.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
            w.UpdateLayout();
        }

        static bool HasScrollWrapper(DependencyObject d, int depth)
        {
            if (d == null || depth > 40) return false;
            var fe = d as FrameworkElement;
            if (fe != null && Equals(fe.Tag, WindowWorkAreaV2214.ScrollTag)) return true;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) if (HasScrollWrapper(VisualTreeHelper.GetChild(d, i), depth + 1)) return true;
            return false;
        }

        public static void Run(Action<string, bool, string> check)
        {
            const string n1 = "210. v2.2.16: Link Sources chooser keeps its compact SizeToContent size with all three options stacked, and windows that fit are not resized";
            BulkScopePickerV2200 picker = null, plain = null;
            Window fitting = null;
            BulkLinkSourcesDialogV2125 bulk = null;
            string fitInfo = "";
            Rect? prevWork = WindowWorkAreaV2214.WorkAreaOverrideForTest;
            try
            {
                WindowWorkAreaV2214.InstallGlobal();
                WindowWorkAreaV2214.WorkAreaOverrideForTest = new Rect(0, 0, 1366, 728);
                WindowWorkAreaV2214.ForceForTestV2216 = true;

                // Reference: same chooser without the work-area clamp or blurred background (2.2.13 behavior).
                WindowWorkAreaV2214.ForceForTestV2216 = false;
                plain = new BulkScopePickerV2200(null, s => { });
                plain.Show();
                Idle(plain);
                double refW = plain.ActualWidth, refH = plain.ActualHeight;
                plain.Close(); plain = null;

                WindowWorkAreaV2214.ForceForTestV2216 = true;
                picker = new BulkScopePickerV2200(null, s => { });
                picker.Show();
                Idle(picker);
                WindowWorkAreaV2214.Attach(picker);
                WindowWorkAreaV2214.Clamp(picker, true, true);
                Idle(picker);
                double w1 = picker.ActualWidth, h1 = picker.ActualHeight;
                bool compact = Math.Abs(w1 - refW) < 1.0 && Math.Abs(h1 - refH) < 1.0 && w1 < 600 && h1 < 400;
                bool blurred = DialogBlurBackgroundV2215.FindBlurImageForTest(picker) != null;

                // All options present, visible, stacked in the same StackPanel (All Mods not pinned to the bottom).
                string[] scopes = { BulkScopePickerV2200.SwitchScope, BulkScopePickerV2200.SmashScope, BulkScopePickerV2200.AllScope };
                bool controls = true;
                Panel parent = null;
                double prevBottom = -1;
                bool stacked = true;
                foreach (var s in scopes)
                {
                    Button b;
                    if (!picker.Buttons.TryGetValue(s, out b) || b == null || !b.IsVisible || b.ActualWidth < 100 || b.ActualHeight < 30) { controls = false; continue; }
                    var p = VisualTreeHelper.GetParent(b) as Panel;
                    if (parent == null) parent = p; else if (!ReferenceEquals(parent, p)) stacked = false;
                    Point pt = b.TransformToAncestor(picker).Transform(new Point(0, 0));
                    if (pt.Y < prevBottom - 0.5 || pt.Y + b.ActualHeight > h1 + 0.5) stacked = false;
                    if (prevBottom >= 0 && pt.Y - prevBottom > 30) stacked = false;
                    prevBottom = pt.Y + b.ActualHeight;
                }
                bool noWrap = !HasScrollWrapper(picker, 0) && !(parent is DockPanel);

                // A fixed-size window that fits keeps its designed size and position.
                fitting = new Window { Width = 500, Height = 360, Left = 100, Top = 60, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, Content = new Grid() };
                fitting.Show();
                Idle(fitting);
                fitting.Left = 100; fitting.Top = 60;   // the self-test guard parks windows off-screen on Loaded
                Idle(fitting);
                WindowWorkAreaV2214.Attach(fitting);
                Idle(fitting);
                bool fitOk = Math.Abs(fitting.Width - 500) < 1 && Math.Abs(fitting.Height - 360) < 1 && Math.Abs(fitting.ActualWidth - 500) < 1.5 && Math.Abs(fitting.ActualHeight - 360) < 1.5
                    && Math.Abs(fitting.Left - 100) < 1 && Math.Abs(fitting.Top - 60) < 1 && !HasScrollWrapper(fitting, 0);
                fitInfo = "fit " + fitting.ActualWidth.ToString("0.#") + "x" + fitting.ActualHeight.ToString("0.#") + " @" + fitting.Left.ToString("0.#") + "," + fitting.Top.ToString("0.#") + " W=" + fitting.Width + " H=" + fitting.Height + " max=" + fitting.MaxWidth + "x" + fitting.MaxHeight + " wrap=" + HasScrollWrapper(fitting, 0);

                // The multi-mod Link Sources list (1180x760 designed) on a 1366x728 work area is only shrunk in height to the work area.
                bulk = new BulkLinkSourcesDialogV2125(null, null, new List<ComponentRow>());
                bulk.Show();
                Idle(bulk);
                WindowWorkAreaV2214.Attach(bulk);
                WindowWorkAreaV2214.Clamp(bulk, true, true);
                Idle(bulk);
                // The CI runner screen is 1024x768, and Windows itself caps a window's width near the screen width, so accept that OS cap.
                double wantBulkW = Math.Min(1180, SystemParameters.PrimaryScreenWidth + 24);
                bool bulkOk = bulk.ActualWidth <= 1180.5 && bulk.ActualWidth >= Math.Min(wantBulkW, bulk.MinWidth + 100) - 1.5 && bulk.ActualWidth >= 1000 && bulk.ActualHeight <= 728.5 && bulk.ActualHeight >= 700;
                fitInfo += " bulk W=" + bulk.Width + " H=" + bulk.Height + " max=" + bulk.MaxWidth + "x" + bulk.MaxHeight + " min=" + bulk.MinWidth + " @" + bulk.Left + "," + bulk.Top + " state=" + bulk.WindowState + " screen=" + SystemParameters.PrimaryScreenWidth + "x" + SystemParameters.PrimaryScreenHeight + " wa=" + SystemParameters.WorkArea;

                check(n1, compact && blurred && controls && stacked && noWrap && fitOk && bulkOk,
                    "chooser=" + w1.ToString("0.#") + "x" + h1.ToString("0.#") + " ref=" + refW.ToString("0.#") + "x" + refH.ToString("0.#") + " compact=" + compact + " blurred=" + blurred
                    + " controls=" + controls + " stacked=" + stacked + " noWrap=" + noWrap + " fit=" + fitOk + " [" + fitInfo + "]" + " bulk=" + bulkOk + " " + (bulk != null ? bulk.ActualWidth.ToString("0.#") + "x" + bulk.ActualHeight.ToString("0.#") : ""));
            }
            catch (Exception ex) { check(n1, false, ex.ToString()); }
            finally
            {
                WindowWorkAreaV2214.ForceForTestV2216 = false;
                WindowWorkAreaV2214.WorkAreaOverrideForTest = prevWork;
                foreach (var w in new Window[] { picker, plain, fitting, bulk }) if (w != null) try { w.Close(); } catch { }
            }

            string cinfo = "";
            const string n2 = "211. v2.2.16: blurred dialog background is centered and uniform-to-fill, and does not change a SizeToContent window's size";
            try
            {
                // Tall window: image cropped evenly top and bottom. Wide window: cropped evenly left and right.
                Rect tall = CenterFillPanelV2216.CenterFillRect(new Size(1280, 720), new Size(400, 600));
                Rect wide = CenterFillPanelV2216.CenterFillRect(new Size(1280, 720), new Size(1200, 300));
                bool tallOk = Math.Abs(tall.Top - (600 - tall.Height) / 2) < 0.01 && Math.Abs(tall.Left + tall.Right - 400) < 0.01 && tall.Height >= 599.9 && tall.Width >= 399.9;
                bool wideOk = Math.Abs(wide.Left - (1200 - wide.Width) / 2) < 0.01 && Math.Abs(wide.Top + wide.Bottom - 300) < 0.01 && wide.Width >= 1199.9 && wide.Height >= 299.9;
                bool aspect = Math.Abs(tall.Width / tall.Height - 1280.0 / 720.0) < 0.001 && Math.Abs(wide.Width / wide.Height - 1280.0 / 720.0) < 0.001;

                var dlg = new Window { SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false, Content = new StackPanel { Width = 200, Height = 120 } };
                dlg.Show();
                Idle(dlg);
                double bw = dlg.ActualWidth, bh = dlg.ActualHeight;
                DialogBlurBackgroundV2215.Apply(dlg);
                Idle(dlg);
                var img = DialogBlurBackgroundV2215.FindBlurImageForTest(dlg);
                bool panelOk = img != null && VisualTreeHelper.GetParent(img) is CenterFillPanelV2216;
                bool sameSize = Math.Abs(dlg.ActualWidth - bw) < 1.0 && Math.Abs(dlg.ActualHeight - bh) < 1.0;
                bool centeredImg = false, fillsSlot = false;
                if (img != null)
                {
                    var host = VisualTreeHelper.GetParent(img) as FrameworkElement;
                    Point ip = img.TransformToAncestor(host).Transform(new Point(0, 0));
                    Rect slot = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(img);   // includes the -44 margin
                    double cx = slot.Left + slot.Width / 2, cy = slot.Top + slot.Height / 2;
                    fillsSlot = slot.Width >= host.ActualWidth - 0.5 && slot.Height >= host.ActualHeight - 0.5;
                    centeredImg = Math.Abs(cx - host.ActualWidth / 2) < 1.5 && Math.Abs(cy - host.ActualHeight / 2) < 1.5;
                    cinfo = "img " + img.ActualWidth.ToString("0.#") + "x" + img.ActualHeight.ToString("0.#") + " @" + ip.X.ToString("0.#") + "," + ip.Y.ToString("0.#") + " host " + host.ActualWidth.ToString("0.#") + "x" + host.ActualHeight.ToString("0.#") + " desired " + img.DesiredSize;
                }
                dlg.Close();
                check(n2, tallOk && wideOk && aspect && panelOk && sameSize && centeredImg && fillsSlot,
                    "tall=" + tallOk + " wide=" + wideOk + " aspect=" + aspect + " panel=" + panelOk + " sameSize=" + sameSize + " (" + bw.ToString("0.#") + "x" + bh.ToString("0.#") + " -> " + dlg.ActualWidth.ToString("0.#") + "x" + dlg.ActualHeight.ToString("0.#") + ") centered=" + centeredImg + " [" + cinfo + "]");
            }
            catch (Exception ex) { check(n2, false, ex.ToString()); }

            const string n3 = "212. v2.2.16: Switch page Install from Link button uses the (Recommended) wording like the Smash Mods page";
            MainWindow mw = null;
            try
            {
                mw = new MainWindow(true);
                mw.Left = -20000; mw.Top = -20000; mw.ShowInTaskbar = false;
                mw.Show();
                Idle(mw);
                var sw = mw.InstallFromLinkSwitchButtonForTestV1435;
                var sm = mw.InstallModFromLinkButtonForTestV1435;
                string swText = sw != null ? Convert.ToString(sw.Content) : "";
                string smText = sm != null ? Convert.ToString(sm.Content) : "";
                bool ok = swText == "Install from Link (Recommended)…" && smText == "Install Mod from Link (Recommended)…";
                check(n3, ok, "switch='" + swText + "' smash='" + smText + "'");
            }
            catch (Exception ex) { check(n3, false, ex.ToString()); }
            finally { if (mw != null) try { mw.Close(); } catch { } }
        }
    }
}
