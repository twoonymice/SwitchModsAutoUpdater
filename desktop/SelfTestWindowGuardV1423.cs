// v1.4.23: Hidden off-screen window guard for automated --test-* runs so self-tests never flash a visible
// window on screen.
using System;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static class SelfTestWindowGuardV1423
    {
        public const double OffscreenCoord = -32000.0;

        public static bool IsActive { get { return Program.SelfTestRunV1422; } }

        static bool globalInstalled = false;

        // Applies hidden off-screen properties to a WPF Window when running inside --test-*.
        public static void Apply(Window w)
        {
            if (w == null || !IsActive) return;
            try
            {
                w.ShowInTaskbar = false;
                w.ShowActivated = false;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                if (!(w.Left <= -10000.0 && w.Top <= -10000.0)) { w.Left = OffscreenCoord; w.Top = OffscreenCoord; }
                w.Opacity = 0.0;
            }
            catch { }
        }

        // Ensures the Application resource dictionary has an implicit Window style for off-screen self-tests
        // and registers a class handler so any Window opened during --test-* stays hidden off-screen.
        public static void InstallGlobal()
        {
            if (!IsActive) return;
            ComboThemeV1424.ApplyGlobal();   // v1.4.24: tests return before the normal Application setup
            if (!globalInstalled)
            {
                globalInstalled = true;
                try
                {
                    EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
                    {
                        var w = s as Window;
                        if (w != null && IsActive) Apply(w);
                    }), true);
                }
                catch { }
            }
            try
            {
                if (Application.Current != null && Application.Current.Resources != null)
                    InstallIntoResources(Application.Current.Resources);
            }
            catch { }
        }

        public static void InstallIntoResources(ResourceDictionary res)
        {
            if (res == null || !IsActive) return;
            try
            {
                var st = new Style(typeof(Window));
                st.Setters.Add(new Setter(Window.ShowInTaskbarProperty, false));
                st.Setters.Add(new Setter(Window.ShowActivatedProperty, false));
                st.Setters.Add(new Setter(Window.LeftProperty, OffscreenCoord));
                st.Setters.Add(new Setter(Window.TopProperty, OffscreenCoord));
                st.Setters.Add(new Setter(UIElement.OpacityProperty, 0.0));
                res[typeof(Window)] = st;
            }
            catch { }
        }
    }
}
