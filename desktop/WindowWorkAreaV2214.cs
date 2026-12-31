// v2.2.14 (Eric): keep every app window inside the live work area of its current monitor (the area not covered by
// the taskbar), so the bottom of the main window and dialogs is never hidden behind the taskbar.
// The work area comes from GetMonitorInfo rcWork (never a fixed taskbar height), converted to WPF DIPs, so any
// taskbar size, position (bottom / top / left / right), DPI scale and monitor is handled. Open windows are
// re-clamped when the taskbar is resized or moved or auto-hide is toggled (WM_SETTINGCHANGE / SPI_SETWORKAREA,
// WM_DISPLAYCHANGE, SystemParameters.StaticPropertyChanged, SystemEvents.DisplaySettingsChanged) and when a
// window moves to another monitor. Maximized windows get WM_GETMINMAXINFO filled from the work area (fixes the
// WPF overlap for borderless windows); with an auto-hidden taskbar, maximized windows leave a 2 px gap on the
// taskbar edge so the taskbar can still pop up.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SwitchAutoUpdater
{
    public static class WindowWorkAreaV2214
    {
        public const string ScrollTag = "WorkAreaScrollV2214";
        public const int AutoHideGapPx = 2;

        static bool installed;
        static readonly List<WeakReference> tracked = new List<WeakReference>();
        static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("StateV2214", typeof(WinState), typeof(WindowWorkAreaV2214));
        static DispatcherTimer debounce;
        static DispatcherTimer autoHideTimerV2215;
        static string lastAutoHideKeyV2215 = "";
        static int autoHidePendingHideTicksV2215;

        public static bool IsInstalled { get { return installed; } }

        // Test hooks: when set, used instead of the live monitor work area (DIPs).
        public static Rect? WorkAreaOverrideForTest;
        public static bool[] AutoHideEdgesOverrideForTest;   // left, top, right, bottom

        sealed class WinState
        {
            public bool Hooked;
            public bool Applying;
            public bool HaveOrig;
            public double MinW, MinH, MaxW, MaxH;
            public bool ShrunkByUs;
            public double UserW = double.NaN, UserH = double.NaN;   // size the window had before we shrank it
            public bool ScrollDone;
        }

        public static void InstallGlobal()
        {
            if (installed) return;
            installed = true;
            try
            {
                EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnLoaded), true);
            }
            catch { }
            try
            {
                SystemParameters.StaticPropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == "WorkArea" || e.PropertyName == "PrimaryScreenHeight" || e.PropertyName == "PrimaryScreenWidth" || string.IsNullOrEmpty(e.PropertyName))
                        ScheduleReclampAll();
                };
            }
            catch { }
            try
            {
                // Fallback: attach any window whose Loaded event was not seen by the class handler.
                var sweep = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                sweep.Tick += (s, e) =>
                {
                    try
                    {
                        SweepUntracked();
                    }
                    catch { }
                };
                sweep.Start();
            }
            catch { }
            try
            {
                // v2.2.15: lightweight 200 ms poll for auto-hidden taskbar pop-up/hide, only active when a window is maximized or near an edge.
                autoHideTimerV2215 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                autoHideTimerV2215.Tick += (s, e) => { try { PollAutoHideTaskbarV2215(); } catch { } };
                autoHideTimerV2215.Start();
            }
            catch { }
            try { SystemEvents.DisplaySettingsChanged += (s, e) => ScheduleReclampAll(); } catch { }
            try { SystemEvents.UserPreferenceChanged += (s, e) => { if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.General) ScheduleReclampAll(); }; } catch { }
        }

        public static bool ForceForTestV2216;   // v2.2.16: lets the self-test exercise the clamp on its hidden off-screen windows

        static bool SkipWindow(Window w)
        {
            if (w == null) return true;
            if (ForceForTestV2216) return Equals(w.Tag, "DragGhostPreviewWindowV170");
            if (Program.SelfTestRunV1422) return true;   // self-test windows stay off-screen and keep their test sizes
            if (w.Left <= -10000.0 || w.Top <= -10000.0) return true;   // hidden helper windows
            if (Equals(w.Tag, "DragGhostPreviewWindowV170")) return true;   // drag preview follows the cursor
            if (w.WindowStyle == WindowStyle.None && w.AllowsTransparency && !w.ShowActivated && !w.IsHitTestVisible && w.Topmost) return true;
            return false;
        }

        // Attaches every window that has a presentation source but was not reached by the Loaded class handler.
        public static void SweepUntracked()
        {
            var found = new List<Window>();
            try { foreach (PresentationSource ps in PresentationSource.CurrentSources) { var hs = ps as HwndSource; var w = hs != null ? hs.RootVisual as Window : null; if (w != null) found.Add(w); } } catch { }
            try { if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (!found.Contains(w)) found.Add(w); } catch { }
            foreach (var w in found) { try { if (!IsTracked(w)) Attach(w); } catch { } }
        }

        static void OnLoaded(object sender, RoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            if (fe == null) return;
            var w = fe as Window;
            if (w == null) w = Window.GetWindow(fe);
            if (w == null || IsTracked(w)) return;
            Attach(w);
        }

        public static void Attach(Window w)
        {
            if (w == null) return;
            var st = w.GetValue(StateProperty) as WinState;
            if (st == null)
            {
                st = new WinState();
                w.SetValue(StateProperty, st);
                tracked.Add(new WeakReference(w));
                w.Closed += (s, e) => { try { tracked.RemoveAll(r => !r.IsAlive || ReferenceEquals(r.Target, s)); } catch { } };
                w.SizeChanged += (s, e) => { var ww = s as Window; if (ww != null) Clamp(ww, false); };
                w.LocationChanged += (s, e) => { var ww = s as Window; if (ww != null) Clamp(ww, false); };
                w.StateChanged += (s, e) => { var ww = s as Window; if (ww != null) Clamp(ww, true); };
                w.ContentRendered += (s, e) => { var ww = s as Window; if (ww != null) Clamp(ww, true); };
            }
            HookSource(w, st);
            if (!SkipWindow(w) && !(w is MainWindow)) DialogBlurBackgroundV2215.Apply(w);   // v2.2.15
            Clamp(w, true);
        }

        public static bool IsTracked(Window w)
        {
            return w != null && w.GetValue(StateProperty) is WinState;
        }

        static void HookSource(Window w, WinState st)
        {
            if (st.Hooked) return;
            try
            {
                var src = PresentationSource.FromVisual(w) as HwndSource;
                if (src == null) return;
                src.AddHook(WndProc);
                st.Hooked = true;
            }
            catch { }
        }

        const int WM_SETTINGCHANGE = 0x001A;
        const int WM_DISPLAYCHANGE = 0x007E;
        const int WM_GETMINMAXINFO = 0x0024;
        const int WM_DPICHANGED = 0x02E0;
        const int SPI_SETWORKAREA = 0x002F;

        static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            try
            {
                if (msg == WM_GETMINMAXINFO) ApplyMinMaxInfo(hwnd, lParam);
                else if (msg == WM_SETTINGCHANGE || msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED) ScheduleReclampAll();
            }
            catch { }
            return IntPtr.Zero;
        }

        // ---------- Win32 ----------
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }
        [StructLayout(LayoutKind.Sequential)]
        struct MINMAXINFO { public POINT ptReserved; public POINT ptMaxSize; public POINT ptMaxPosition; public POINT ptMinTrackSize; public POINT ptMaxTrackSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }

        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO mi);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);

        const uint MONITOR_DEFAULTTONEAREST = 2;
        const uint ABM_GETSTATE = 4, ABM_GETAUTOHIDEBAREX = 11;
        const int ABS_AUTOHIDE = 1;

        // Monitor and work area of the window's current monitor, in physical pixels.
        static bool GetMonitorRects(Window w, out RECT mon, out RECT work, out double sx, out double sy)
        {
            mon = new RECT(); work = new RECT();
            sx = 1; sy = 1;
            try
            {
                var src = PresentationSource.FromVisual(w) as HwndSource;
                if (src != null && src.CompositionTarget != null)
                {
                    sx = src.CompositionTarget.TransformToDevice.M11;
                    sy = src.CompositionTarget.TransformToDevice.M22;
                }
                else
                {
                    var wa = SystemParameters.WorkArea;
                    mon.Left = 0; mon.Top = 0; mon.Right = (int)SystemParameters.PrimaryScreenWidth; mon.Bottom = (int)SystemParameters.PrimaryScreenHeight;
                    work.Left = (int)wa.Left; work.Top = (int)wa.Top; work.Right = (int)wa.Right; work.Bottom = (int)wa.Bottom;
                    return true;
                }
                IntPtr hmon = MonitorFromWindow(src.Handle, MONITOR_DEFAULTTONEAREST);
                var mi = new MONITORINFO(); mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (hmon == IntPtr.Zero || !GetMonitorInfo(hmon, ref mi)) return false;
                mon = mi.rcMonitor; work = mi.rcWork;
                if (UiPrefsV166.AutoHideTaskbarRoomV2215) ApplyLiveAutoHideTaskbarV2215(mon, ref work);
                return true;
            }
            catch { return false; }
        }

        // Auto-hide taskbar edges on the monitor (left, top, right, bottom).
        static bool[] AutoHideEdges(RECT monPx)
        {
            var edges = new bool[4];
            if (AutoHideEdgesOverrideForTest != null) return AutoHideEdgesOverrideForTest;
            try
            {
                var st = new APPBARDATA(); st.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                if (((int)SHAppBarMessage(ABM_GETSTATE, ref st).ToUInt64() & ABS_AUTOHIDE) == 0) return edges;
                for (uint edge = 0; edge < 4; edge++)
                {
                    var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                    d.uEdge = edge; d.rc = monPx;
                    if (SHAppBarMessage(ABM_GETAUTOHIDEBAREX, ref d) != UIntPtr.Zero) edges[edge] = true;
                }
            }
            catch { }
            return edges;
        }

        // v2.2.15 (pure, testable): shrinks workPx when an auto-hide taskbar is visibly popped up on the given edge
        // (0=Left, 1=Top, 2=Right, 3=Bottom). Hidden auto-hide bars only peek 1-2 px into the monitor (<= 6 px), so
        // they leave workPx untouched until the bar actually slides out.
        public static Rect ApplyAutoHideTaskbarInset(Rect workPx, Rect monPx, int edge, Rect trayPx, bool trayVisible)
        {
            if (!trayVisible || trayPx.Width <= 0 || trayPx.Height <= 0 || monPx.Width <= 0 || monPx.Height <= 0) return workPx;
            double l = workPx.Left, t = workPx.Top, r = workPx.Right, b = workPx.Bottom;
            const double minPopPx = 6.0;
            if (edge == 3)   // Bottom
            {
                if (trayPx.Bottom >= monPx.Bottom - 4 && trayPx.Left < monPx.Right && trayPx.Right > monPx.Left)
                {
                    double overlap = monPx.Bottom - Math.Max(monPx.Top, trayPx.Top);
                    if (overlap > minPopPx && overlap < monPx.Height * 0.4)
                        b = Math.Min(b, trayPx.Top);
                }
            }
            else if (edge == 1)   // Top
            {
                if (trayPx.Top <= monPx.Top + 4 && trayPx.Left < monPx.Right && trayPx.Right > monPx.Left)
                {
                    double overlap = Math.Min(monPx.Bottom, trayPx.Bottom) - monPx.Top;
                    if (overlap > minPopPx && overlap < monPx.Height * 0.4)
                        t = Math.Max(t, trayPx.Bottom);
                }
            }
            else if (edge == 0)   // Left
            {
                if (trayPx.Left <= monPx.Left + 4 && trayPx.Top < monPx.Bottom && trayPx.Bottom > monPx.Top)
                {
                    double overlap = Math.Min(monPx.Right, trayPx.Right) - monPx.Left;
                    if (overlap > minPopPx && overlap < monPx.Width * 0.4)
                        l = Math.Max(l, trayPx.Right);
                }
            }
            else if (edge == 2)   // Right
            {
                if (trayPx.Right >= monPx.Right - 4 && trayPx.Top < monPx.Bottom && trayPx.Bottom > monPx.Top)
                {
                    double overlap = monPx.Right - Math.Max(monPx.Left, trayPx.Left);
                    if (overlap > minPopPx && overlap < monPx.Width * 0.4)
                        r = Math.Min(r, trayPx.Left);
                }
            }
            if (r <= l || b <= t) return workPx;
            return new Rect(l, t, r - l, b - t);
        }

        static void ApplyLiveAutoHideTaskbarV2215(RECT monPx, ref RECT workPx)
        {
            if (AutoHideEdgesOverrideForTest != null) return;
            try
            {
                var st = new APPBARDATA(); st.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                if (((int)SHAppBarMessage(ABM_GETSTATE, ref st).ToUInt64() & ABS_AUTOHIDE) == 0) return;

                var monR = new Rect(monPx.Left, monPx.Top, Math.Max(0, monPx.Right - monPx.Left), Math.Max(0, monPx.Bottom - monPx.Top));
                var workR = new Rect(workPx.Left, workPx.Top, Math.Max(0, workPx.Right - workPx.Left), Math.Max(0, workPx.Bottom - workPx.Top));
                bool anyBar = false;
                for (uint edge = 0; edge < 4; edge++)
                {
                    var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                    d.uEdge = edge; d.rc = monPx;
                    IntPtr barHwnd = (IntPtr)SHAppBarMessage(ABM_GETAUTOHIDEBAREX, ref d).ToUInt64();
                    if (barHwnd == IntPtr.Zero) continue;
                    anyBar = true;
                    RECT tr;
                    if (GetWindowRect(barHwnd, out tr))
                    {
                        var trayR = new Rect(tr.Left, tr.Top, Math.Max(0, tr.Right - tr.Left), Math.Max(0, tr.Bottom - tr.Top));
                        workR = ApplyAutoHideTaskbarInset(workR, monR, (int)edge, trayR, IsWindowVisible(barHwnd));
                    }
                }
                if (!anyBar)
                {
                    // Fallback to Shell_TrayWnd on primary monitor if ABM_GETAUTOHIDEBAREX returned zero.
                    IntPtr tray = FindWindow("Shell_TrayWnd", null);
                    RECT tr;
                    if (tray != IntPtr.Zero && GetWindowRect(tray, out tr))
                    {
                        var trayR = new Rect(tr.Left, tr.Top, Math.Max(0, tr.Right - tr.Left), Math.Max(0, tr.Bottom - tr.Top));
                        int edge = tr.Top > (monPx.Top + monPx.Bottom) / 2 ? 3 : tr.Bottom < (monPx.Top + monPx.Bottom) / 2 ? 1 : tr.Left < (monPx.Left + monPx.Right) / 2 ? 0 : 2;
                        workR = ApplyAutoHideTaskbarInset(workR, monR, edge, trayR, IsWindowVisible(tray));
                    }
                }
                workPx.Left = (int)Math.Round(workR.Left);
                workPx.Top = (int)Math.Round(workR.Top);
                workPx.Right = (int)Math.Round(workR.Right);
                workPx.Bottom = (int)Math.Round(workR.Bottom);
            }
            catch { }
        }

        static void PollAutoHideTaskbarV2215()
        {
            if (Program.SelfTestRunV1422) return;
            if (!UiPrefsV166.AutoHideTaskbarRoomV2215)
            {
                if (lastAutoHideKeyV2215.Length > 0) { lastAutoHideKeyV2215 = ""; ReclampAll(); }
                return;
            }
            var st = new APPBARDATA(); st.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
            if (((int)SHAppBarMessage(ABM_GETSTATE, ref st).ToUInt64() & ABS_AUTOHIDE) == 0)
            {
                if (lastAutoHideKeyV2215.Length > 0) { lastAutoHideKeyV2215 = ""; ReclampAll(); }
                return;
            }

            // Only poll taskbar geometry when at least one visible window is maximized or near a monitor edge.
            var wins = new List<Window>();
            foreach (var r in tracked.ToArray())
            {
                var w = r.Target as Window;
                if (w != null && w.IsVisible && w.WindowState != WindowState.Minimized && !SkipWindow(w)) wins.Add(w);
            }
            if (wins.Count == 0) return;

            var sb = new System.Text.StringBuilder();
            bool anyInset = false;
            bool anyRelevant = false;
            foreach (var w in wins)
            {
                RECT mon, wk; double sx, sy;
                if (!GetMonitorRects(w, out mon, out wk, out sx, out sy)) continue;
                bool nearEdge = w.WindowState == WindowState.Maximized;
                if (!nearEdge && sx > 0 && sy > 0)
                {
                    double wl = w.Left * sx, wt = w.Top * sy, wr = (w.Left + (w.ActualWidth > 0 ? w.ActualWidth : w.Width)) * sx, wb = (w.Top + (w.ActualHeight > 0 ? w.ActualHeight : w.Height)) * sy;
                    if (Math.Abs(wb - mon.Bottom) <= 80 || Math.Abs(wt - mon.Top) <= 80 || Math.Abs(wl - mon.Left) <= 80 || Math.Abs(wr - mon.Right) <= 80)
                        nearEdge = true;
                }
                if (!nearEdge) continue;
                anyRelevant = true;
                if (wk.Left > mon.Left || wk.Top > mon.Top || wk.Right < mon.Right || wk.Bottom < mon.Bottom) anyInset = true;
                sb.Append(wk.Left).Append(',').Append(wk.Top).Append(',').Append(wk.Right).Append(',').Append(wk.Bottom).Append(';');
            }
            if (!anyRelevant) return;
            string key = sb.ToString();
            if (key == lastAutoHideKeyV2215) { autoHidePendingHideTicksV2215 = 0; return; }
            if (lastAutoHideKeyV2215.Length == 0) { lastAutoHideKeyV2215 = key; if (anyInset) ReclampAll(); return; }

            // React immediately when the taskbar pops up; debounce 1 tick (200 ms) when it hides to avoid flicker.
            if (!anyInset && autoHidePendingHideTicksV2215 < 1)
            {
                autoHidePendingHideTicksV2215++;
                return;
            }
            autoHidePendingHideTicksV2215 = 0;
            lastAutoHideKeyV2215 = key;
            ReclampAll();
        }


        // Live work area of the window's current monitor in WPF DIPs (same coordinate space as Window.Left/Top).
        public static bool TryGetWorkArea(Window w, bool maximizedGap, out Rect work)
        {
            work = Rect.Empty;
            if (WorkAreaOverrideForTest.HasValue) { work = WorkAreaOverrideForTest.Value; return true; }
            RECT mon, wk; double sx, sy;
            if (!GetMonitorRects(w, out mon, out wk, out sx, out sy)) return false;
            if (sx <= 0) sx = 1; if (sy <= 0) sy = 1;
            int l = wk.Left, t = wk.Top, r = wk.Right, b = wk.Bottom;
            if (maximizedGap)
            {
                var e = AutoHideEdges(mon);
                if (e[0] && l <= mon.Left) l += AutoHideGapPx;
                if (e[1] && t <= mon.Top) t += AutoHideGapPx;
                if (e[2] && r >= mon.Right) r -= AutoHideGapPx;
                if (e[3] && b >= mon.Bottom) b -= AutoHideGapPx;
            }
            work = new Rect(l / sx, t / sy, Math.Max(0, r - l) / sx, Math.Max(0, b - t) / sy);
            return work.Width > 0 && work.Height > 0;
        }

        static void ApplyMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            var src = HwndSource.FromHwnd(hwnd);
            var w = src != null ? src.RootVisual as Window : null;
            if (w == null || SkipWindow(w)) return;
            RECT mon, wk; double sx, sy;
            if (!GetMonitorRects(w, out mon, out wk, out sx, out sy)) return;
            int l = wk.Left, t = wk.Top, r = wk.Right, b = wk.Bottom;
            var e = AutoHideEdges(mon);
            if (e[0] && l <= mon.Left) l += AutoHideGapPx;
            if (e[1] && t <= mon.Top) t += AutoHideGapPx;
            if (e[2] && r >= mon.Right) r -= AutoHideGapPx;
            if (e[3] && b >= mon.Bottom) b -= AutoHideGapPx;
            var mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
            mmi.ptMaxPosition.X = l - mon.Left;
            mmi.ptMaxPosition.Y = t - mon.Top;
            mmi.ptMaxSize.X = Math.Max(0, r - l);
            mmi.ptMaxSize.Y = Math.Max(0, b - t);
            Marshal.StructureToPtr(mmi, lParam, false);
        }

        // ---------- clamp math (pure, testable) ----------
        // Fits a window rectangle inside the work area: shrinks it if larger, then moves it fully inside.
        public static Rect ClampRect(Rect win, Rect work)
        {
            double width = win.Width, height = win.Height;
            if (double.IsNaN(width) || width > work.Width) width = work.Width;
            if (double.IsNaN(height) || height > work.Height) height = work.Height;
            double left = win.Left, top = win.Top;
            if (double.IsNaN(left)) left = work.Left + (work.Width - width) / 2;
            if (double.IsNaN(top)) top = work.Top + (work.Height - height) / 2;
            if (left + width > work.Right) left = work.Right - width;
            if (top + height > work.Bottom) top = work.Bottom - height;
            if (left < work.Left) left = work.Left;
            if (top < work.Top) top = work.Top;
            return new Rect(left, top, width, height);
        }

        // ---------- applying ----------
        public static void Clamp(Window w, bool force)
        {
            Clamp(w, force, false);
        }

        public static void Clamp(Window w, bool force, bool allowGrowBack)
        {
            if (SkipWindow(w)) return;
            var st = w.GetValue(StateProperty) as WinState;
            if (st == null) return;
            if (st.Applying) return;
            if (!w.IsLoaded && !force) return;
            if (w.WindowState == WindowState.Minimized) return;
            HookSource(w, st);
            st.Applying = true;
            try
            {
                if (!st.HaveOrig)
                {
                    st.HaveOrig = true;
                    st.MinW = w.MinWidth; st.MinH = w.MinHeight; st.MaxW = w.MaxWidth; st.MaxH = w.MaxHeight;
                }
                bool maximized = w.WindowState == WindowState.Maximized;
                Rect work;
                if (!TryGetWorkArea(w, maximized, out work)) return;

                // Size limits follow the live work area (also caps SizeToContent growth).
                double maxW = Math.Min(st.MaxW, work.Width), maxH = Math.Min(st.MaxH, work.Height);
                if (w.MaxWidth != maxW) w.MaxWidth = maxW;
                if (w.MaxHeight != maxH) w.MaxHeight = maxH;
                double minW = Math.Min(st.MinW, maxW), minH = Math.Min(st.MinH, maxH);
                if (w.MinWidth != minW) w.MinWidth = minW;
                if (w.MinHeight != minH) w.MinHeight = minH;

                if (maximized) return;   // WM_GETMINMAXINFO keeps maximized windows in the work area

                double width = w.ActualWidth > 0 ? w.ActualWidth : w.Width;
                double height = w.ActualHeight > 0 ? w.ActualHeight : w.Height;
                if (double.IsNaN(width) || double.IsNaN(height)) return;

                // Give back size we took away earlier if the work area grew again (e.g. taskbar auto-hide turned on).
                if (st.ShrunkByUs && allowGrowBack)
                {
                    double wantW = double.IsNaN(st.UserW) ? width : st.UserW;
                    double wantH = double.IsNaN(st.UserH) ? height : st.UserH;
                    if (w.SizeToContent == SizeToContent.WidthAndHeight || w.SizeToContent == SizeToContent.Width) wantW = Math.Max(wantW, width);
                    if (w.SizeToContent == SizeToContent.WidthAndHeight || w.SizeToContent == SizeToContent.Height) wantH = Math.Max(wantH, height);
                    double newW = Math.Min(wantW, work.Width), newH = Math.Min(wantH, work.Height);
                    if (newW > width + 0.5 && w.SizeToContent != SizeToContent.WidthAndHeight && w.SizeToContent != SizeToContent.Width) { w.Width = newW; width = newW; }
                    if (newH > height + 0.5 && w.SizeToContent != SizeToContent.WidthAndHeight && w.SizeToContent != SizeToContent.Height) { w.Height = newH; height = newH; }
                    if (width >= wantW - 0.5 && height >= wantH - 0.5) { st.ShrunkByUs = false; st.UserW = double.NaN; st.UserH = double.NaN; }
                }

                Rect cur = new Rect(w.Left, w.Top, width, height);
                Rect fit = ClampRect(cur, work);
                bool shrinkW = fit.Width < width - 0.5, shrinkH = fit.Height < height - 0.5;
                bool overflowed = shrinkW || shrinkH;
                if (shrinkW || shrinkH)
                {
                    if (!st.ShrunkByUs) { st.UserW = width; st.UserH = height; }
                    st.ShrunkByUs = true;
                    if (shrinkW && w.SizeToContent != SizeToContent.WidthAndHeight && w.SizeToContent != SizeToContent.Width) w.Width = fit.Width;
                    if (shrinkH && w.SizeToContent != SizeToContent.WidthAndHeight && w.SizeToContent != SizeToContent.Height) w.Height = fit.Height;
                }
                if (!double.IsNaN(w.Left) && Math.Abs(fit.Left - w.Left) > 0.5) w.Left = fit.Left;
                if (!double.IsNaN(w.Top) && Math.Abs(fit.Top - w.Top) > 0.5) w.Top = fit.Top;

                // v2.2.16 (Eric): only windows that were actually shrunk because they overflow the work area get the
                // scroll wrapper / pinned bottom button row. Windows that fit keep their designed layout untouched
                // (2.2.14/2.2.15 also wrapped SizeToContent windows that merely sat at their MaxWidth/MaxHeight cap,
                // which pinned "All Mods" to the bottom of the Link Sources chooser).
                bool cappedByUs = false;
                if (!overflowed && w.SizeToContent != SizeToContent.Manual && ((w.ActualHeight >= maxH - 1.0) || (w.ActualWidth >= maxW - 1.0)))
                    cappedByUs = ContentWantsMoreThanV2216(w, maxW, maxH);
                if (overflowed || cappedByUs) EnsureScrollable(w, st);
            }
            catch { }
            finally { st.Applying = false; }
        }

        static void ScheduleReclampAll()
        {
            try
            {
                var disp = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
                disp.BeginInvoke(new Action(() =>
                {
                    if (debounce == null)
                    {
                        debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                        debounce.Tick += (s, e) => { debounce.Stop(); ReclampAll(); };
                    }
                    debounce.Stop(); debounce.Start();
                }));
            }
            catch { }
        }

        public static void ReclampAll()
        {
            var list = new List<Window>();
            foreach (var r in tracked.ToArray()) { var w = r.Target as Window; if (w != null) list.Add(w); }
            try { if (Application.Current != null) foreach (Window w in Application.Current.Windows) if (!list.Contains(w)) list.Add(w); } catch { }
            foreach (var w in list)
            {
                try
                {
                    if (!IsTracked(w)) Attach(w);
                    else Clamp(w, true, true);
                    if (w.WindowState == WindowState.Maximized && !SkipWindow(w)) RefreshMaximized(w);
                }
                catch { }
            }
        }

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);

        // A maximized window does not re-read WM_GETMINMAXINFO until it is re-maximized.
        static void RefreshMaximized(Window w)
        {
            try
            {
                var src = PresentationSource.FromVisual(w) as HwndSource;
                if (src == null) return;
                RECT mon, wk; double sx, sy;
                if (!GetMonitorRects(w, out mon, out wk, out sx, out sy)) return;
                int l = wk.Left, t = wk.Top, r = wk.Right, b = wk.Bottom;
                var e = AutoHideEdges(mon);
                if (e[0] && l <= mon.Left) l += AutoHideGapPx;
                if (e[1] && t <= mon.Top) t += AutoHideGapPx;
                if (e[2] && r >= mon.Right) r -= AutoHideGapPx;
                if (e[3] && b >= mon.Bottom) b -= AutoHideGapPx;
                SetWindowPos(src.Handle, IntPtr.Zero, l, t, r - l, b - t, 0x0004 | 0x0010);   // SWP_NOZORDER | SWP_NOACTIVATE
            }
            catch { }
        }

        // ---------- scrolling when content no longer fits ----------
        static bool IsButtonBar(UIElement e)
        {
            if (e is Button) return true;
            var p = e as Panel;
            if (p == null)
            {
                var b = e as Border;
                if (b != null) return IsButtonBar(b.Child);
                return false;
            }
            int buttons = 0, others = 0;
            foreach (UIElement c in p.Children)
            {
                if (c is Button) buttons++;
                else if (c is Panel || c is Border) { if (IsButtonBar(c)) buttons++; else others++; }
                else if (c is TextBlock && ((TextBlock)c).Text.Trim().Length == 0) { }
                else others++;
            }
            return buttons > 0 && others == 0;
        }

        static ScrollViewer MakeScroll(UIElement content)
        {
            return new ScrollViewer
            {
                Content = content,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Focusable = false,
                Tag = ScrollTag
            };
        }

        // v2.2.16: true when a SizeToContent window sits at the work-area cap because its content is larger than the
        // work area (the cap is what keeps it inside). A window whose own MaxWidth/MaxHeight caps it is left alone.
        static bool ContentWantsMoreThanV2216(Window w, double maxW, double maxH)
        {
            try
            {
                var content = w.Content as UIElement;
                if (content == null) return false;
                content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Size want = content.DesiredSize;
                double chromeW = Math.Max(0, w.ActualWidth - ((content as FrameworkElement) != null ? ((FrameworkElement)content).ActualWidth : w.ActualWidth));
                double chromeH = Math.Max(0, w.ActualHeight - ((content as FrameworkElement) != null ? ((FrameworkElement)content).ActualHeight : w.ActualHeight));
                bool hCapped = w.SizeToContent == SizeToContent.Height || w.SizeToContent == SizeToContent.WidthAndHeight;
                bool wCapped = w.SizeToContent == SizeToContent.Width || w.SizeToContent == SizeToContent.WidthAndHeight;
                bool tooTall = hCapped && w.ActualHeight >= maxH - 1.0 && maxH <= w.MaxHeight + 0.5 && want.Height + chromeH > maxH + 1.0;
                bool tooWide = wCapped && w.ActualWidth >= maxW - 1.0 && want.Width + chromeW > maxW + 1.0;
                w.InvalidateMeasure();
                return tooTall || tooWide;
            }
            catch { return false; }
        }

        static void EnsureScrollable(Window w, WinState st)
        {
            if (w is MainWindow) return;   // the main window's lists already scroll
            var root = DialogBlurBackgroundV2215.GetInnerContent(w);
            if (root == null || root is ScrollViewer || Equals(root.Tag, ScrollTag)) return;
            try
            {
                var dock = root as DockPanel;
                if (dock != null)
                {
                    var bottoms = new List<UIElement>();
                    var mids = new List<UIElement>();
                    foreach (UIElement c in dock.Children)
                    {
                        var d = DockPanel.GetDock(c);
                        if (d == Dock.Bottom) bottoms.Add(c); else if (d != Dock.Top) mids.Add(c);
                    }
                    if (mids.Count == 1 && mids[0] is ScrollViewer) { st.ScrollDone = true; return; }
                    if (mids.Count == 0) return;
                    if (mids.Count == 1)
                    {
                        var only = mids[0];
                        int idx = dock.Children.IndexOf(only);
                        var dd = DockPanel.GetDock(only);
                        dock.Children.RemoveAt(idx);
                        var sv1 = MakeScroll(only);
                        DockPanel.SetDock(sv1, dd);
                        dock.Children.Insert(idx, sv1);
                    }
                    else
                    {
                        var inner = new DockPanel { LastChildFill = dock.LastChildFill };
                        foreach (var m in mids) { var dd = DockPanel.GetDock(m); dock.Children.Remove(m); DockPanel.SetDock(m, dd); inner.Children.Add(m); }
                        dock.Children.Add(MakeScroll(inner));
                    }
                    st.ScrollDone = true;
                    return;
                }
                var sp = root as StackPanel;
                if (sp != null && sp.Orientation == Orientation.Vertical)
                {
                    UIElement last = sp.Children.Count > 0 ? sp.Children[sp.Children.Count - 1] : null;
                    var outer = new DockPanel { Margin = sp.Margin };
                    sp.Margin = new Thickness(0);
                    if (last != null && sp.Children.Count > 1 && IsButtonBar(last))
                    {
                        sp.Children.Remove(last);
                        DockPanel.SetDock(last, Dock.Bottom);
                        outer.Children.Add(last);
                    }
                    DialogBlurBackgroundV2215.DetachInnerContent(w);
                    outer.Children.Add(MakeScroll(sp));
                    DialogBlurBackgroundV2215.SetInnerContent(w, outer);
                    st.ScrollDone = true;
                    return;
                }
                DialogBlurBackgroundV2215.DetachInnerContent(w);
                DialogBlurBackgroundV2215.SetInnerContent(w, MakeScroll(root));
                st.ScrollDone = true;
            }
            catch { }
        }
    }
}
