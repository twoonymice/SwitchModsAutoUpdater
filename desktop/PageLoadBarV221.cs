// v2.2.1 (Eric): thin page-loading progress bar at the top of the window or dialog when moving between
// pages or views. Determinate when the step count is known, indeterminate otherwise. Shown only when loading
// takes longer than about 150 ms, hidden as soon as the content is ready. Never blocks input. Shared by
// Hardware Mode and Emulator Mode.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class PageLoadBarV221
    {
        public const int DelayMs = 150;
        public static readonly Color Accent = Color.FromRgb(0x3B, 0x5B, 0xDB);
        sealed class State
        {
            public TopBarAdorner Adorner;
            public DispatcherTimer Delay;
            public DispatcherTimer Safety;
            public int Depth;
            public bool Shown;
            public int Done, Total;
            public int Seq;
        }
        static readonly ConditionalWeakTable<Window, State> states = new ConditionalWeakTable<Window, State>();
        public static int ShownCountForTest;
        static bool installed;
        // Every window / dialog shows the bar while its content first loads.
        public static void Install()
        {
            if (installed) return;
            installed = true;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
            {
                var w = s as Window;
                if (w != null && ReferenceEquals(e.OriginalSource, w)) Pulse(w);
            }));
        }

        sealed class TopBarAdorner : Adorner
        {
            public readonly ProgressBar Bar;
            public readonly System.Windows.Controls.TextBlock Label = new System.Windows.Controls.TextBlock { Foreground = System.Windows.Media.Brushes.White, FontSize = 11, Margin = new Thickness(6, 4, 0, 0), Visibility = Visibility.Collapsed, Tag = "PageLoadBarLabelV225" };   // v2.2.5
            public TopBarAdorner(UIElement adorned) : base(adorned)
            {
                IsHitTestVisible = false;
                Bar = new ProgressBar
                {
                    Height = 3, Minimum = 0, Maximum = 1, IsIndeterminate = true, IsHitTestVisible = false,
                    Foreground = new SolidColorBrush(Accent), Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)),
                    BorderThickness = new Thickness(0), Tag = "PageLoadBarV221"
                };
                AddVisualChild(Bar);
                AddVisualChild(Label);
            }
            protected override int VisualChildrenCount { get { return 2; } }
            protected override Visual GetVisualChild(int index) { return index == 0 ? (Visual)Bar : Label; }
            protected override Size MeasureOverride(Size constraint) { Bar.Measure(constraint); Label.Measure(constraint); return new Size(0, 0); }
            protected override Size ArrangeOverride(Size finalSize) { Bar.Arrange(new Rect(0, 0, finalSize.Width, 3)); Label.Arrange(new Rect(0, 3, finalSize.Width, Label.DesiredSize.Height)); return finalSize; }
        }

        static State Get(Window w)
        {
            State s;
            if (!states.TryGetValue(w, out s)) { s = new State(); states.Add(w, s); }
            return s;
        }

        static bool EnsureAdorner(Window w, State s)
        {
            if (s.Adorner != null) return true;
            var root = w.Content as UIElement;
            if (root == null) return false;
            var layer = AdornerLayer.GetAdornerLayer(root);
            if (layer == null) return false;
            s.Adorner = new TopBarAdorner(root);
            s.Adorner.Visibility = Visibility.Collapsed;
            layer.Add(s.Adorner);
            return true;
        }

        public static Window WindowOf(DependencyObject d)
        {
            try
            {
                if (d == null) return Application.Current != null ? Application.Current.MainWindow : null;
                var w = d as Window;
                if (w != null) return w;
                return Window.GetWindow(d);
            }
            catch { return null; }
        }

        // Starts a load. total <= 0 means indeterminate.
        public static void Begin(Window w, int total)
        {
            try
            {
                if (w == null) return;
                if (!w.Dispatcher.CheckAccess()) { w.Dispatcher.BeginInvoke(new Action(() => Begin(w, total))); return; }
                var s = Get(w);
                s.Depth++;
                s.Done = 0; s.Total = total;
                int seq = ++s.Seq;
                if (s.Delay == null)
                {
                    s.Delay = new DispatcherTimer(DispatcherPriority.Normal, w.Dispatcher) { Interval = TimeSpan.FromMilliseconds(DelayMs) };
                    s.Delay.Tick += (a, b) =>
                    {
                        s.Delay.Stop();
                        if (s.Depth <= 0 || s.Shown) return;
                        if (!EnsureAdorner(w, s)) return;
                        Apply(s);
                        s.Adorner.Visibility = Visibility.Visible;
                        s.Shown = true;
                        ShownCountForTest++;
                    };
                }
                if (s.Safety == null)
                {
                    s.Safety = new DispatcherTimer(DispatcherPriority.Background, w.Dispatcher) { Interval = TimeSpan.FromSeconds(20) };
                    s.Safety.Tick += (a, b) => { s.Safety.Stop(); s.Depth = 0; Hide(s); };
                }
                if (!s.Shown && !s.Delay.IsEnabled) s.Delay.Start();
                s.Safety.Stop(); s.Safety.Start();
                if (s.Shown) Apply(s);
            }
            catch { }
        }

        static void Apply(State s)
        {
            if (s.Adorner == null) return;
            var bar = s.Adorner.Bar;
            if (s.Total > 0)
            {
                bar.IsIndeterminate = false;
                bar.Maximum = s.Total;
                bar.Value = Math.Max(0, Math.Min(s.Total, s.Done));
            }
            else { bar.IsIndeterminate = true; bar.Maximum = 1; bar.Value = 0; }
        }

        // v2.2.5: small text under the bar, e.g. "3 of 12 thumbnails". Empty hides it.
        public static void SetLabelV225(Window w, string text)
        {
            try
            {
                if (w == null) return;
                if (!w.Dispatcher.CheckAccess()) { w.Dispatcher.BeginInvoke(new Action(() => SetLabelV225(w, text))); return; }
                var s = Get(w);
                if (s.Adorner == null) return;
                s.Adorner.Label.Text = text ?? "";
                s.Adorner.Label.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            }
            catch { }
        }

        public static void Report(Window w, int done, int total)
        {
            try
            {
                if (w == null) return;
                if (!w.Dispatcher.CheckAccess()) { w.Dispatcher.BeginInvoke(new Action(() => Report(w, done, total))); return; }
                var s = Get(w);
                s.Done = done; s.Total = total;
                if (s.Shown) Apply(s);
            }
            catch { }
        }

        // Ends one load; hides when the content is ready (all nested loads ended), after the pending render.
        public static void End(Window w)
        {
            try
            {
                if (w == null) return;
                if (!w.Dispatcher.CheckAccess()) { w.Dispatcher.BeginInvoke(new Action(() => End(w))); return; }
                var s = Get(w);
                if (s.Depth > 0) s.Depth--;
                if (s.Depth > 0) return;
                w.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
                {
                    if (s.Depth > 0) return;
                    if (s.Delay != null) s.Delay.Stop();
                    if (s.Safety != null) s.Safety.Stop();
                    Hide(s);
                }));
            }
            catch { }
        }

        static void Hide(State s)
        {
            if (s.Adorner != null) s.Adorner.Visibility = Visibility.Collapsed;
            s.Shown = false;
        }

        // Begin now, end after the UI thread has rendered the change (for synchronous view switches).
        public static void Pulse(Window w)
        {
            Begin(w, 0);
            End(w);
        }

        public static bool IsShownForTest(Window w)
        {
            State s;
            return w != null && states.TryGetValue(w, out s) && s.Shown;
        }
        public static bool IsIndeterminateForTest(Window w)
        {
            State s;
            return w != null && states.TryGetValue(w, out s) && s.Adorner != null && s.Adorner.Bar.IsIndeterminate;
        }
        public static double ValueForTest(Window w)
        {
            State s;
            if (w == null || !states.TryGetValue(w, out s) || s.Adorner == null) return -1;
            return s.Adorner.Bar.Maximum > 0 ? s.Adorner.Bar.Value / s.Adorner.Bar.Maximum : -1;
        }
    }
}
