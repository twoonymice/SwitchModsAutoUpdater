// v1.6.7: app-wide high-contrast dark TabItem style (replaces WPF's default light tab chrome,
// whose dark header text blended into the dark tab backgrounds in Troubleshoot Hub / Settings / Config Editor).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class TabThemeV167
    {
        public const string StyleTag = "DarkTabItemStyleV167";
        static Style cached;

        static SolidColorBrush C(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }

        public static Style DarkTabItemStyle()
        {
            if (cached != null) return cached;
            string xaml =
@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type TabItem}'>
  <Setter Property='Foreground' Value='#D0DAE8'/>
  <Setter Property='Background' Value='#1E2430'/>
  <Setter Property='FontWeight' Value='SemiBold'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='{x:Type TabItem}'>
        <Border x:Name='Bd' Background='#1E2430' BorderBrush='#334155' BorderThickness='1,1,1,0' CornerRadius='6,6,0,0' Margin='0,0,3,0' Padding='12,6,12,6' SnapsToDevicePixels='True'>
          <Grid>
            <ContentPresenter x:Name='Cp' ContentSource='Header' HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='#D0DAE8'/>
            <Border x:Name='Accent' Height='3' VerticalAlignment='Bottom' Margin='-12,-6,-12,-6' Background='#38BDF8' Visibility='Collapsed'/>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='Bd' Property='Background' Value='#283447'/>
            <Setter TargetName='Cp' Property='TextElement.Foreground' Value='#FFFFFF'/>
            <Setter Property='Foreground' Value='#FFFFFF'/>
          </Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='Bd' Property='Background' Value='#263B59'/>
            <Setter TargetName='Bd' Property='BorderBrush' Value='#38BDF8'/>
            <Setter TargetName='Cp' Property='TextElement.Foreground' Value='#FFFFFF'/>
            <Setter TargetName='Accent' Property='Visibility' Value='Visible'/>
            <Setter Property='Foreground' Value='#FFFFFF'/>
            <Setter Property='FontWeight' Value='Bold'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'>
            <Setter TargetName='Cp' Property='TextElement.Foreground' Value='#7A8494'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
            cached = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            cached.Seal();
            return cached;
        }

        // Registers the style globally so every TabItem in every window/dialog uses it by default.
        public static void RegisterGlobal()
        {
            try
            {
                var app = Application.Current;
                if (app == null) app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources[typeof(TabItem)] = DarkTabItemStyle();
            }
            catch { }
        }

        // Explicit per-control application (belt and braces on top of the global registration).
        public static void Apply(TabControl tc)
        {
            try
            {
                if (tc == null) return;
                tc.Resources[typeof(TabItem)] = DarkTabItemStyle();
                foreach (var it in tc.Items)
                {
                    var ti = it as TabItem;
                    if (ti != null) ti.Style = DarkTabItemStyle();
                }
            }
            catch { }
        }
    }

    public partial class MainWindow
    {
        // Called for every window as it loads, so dialogs created anywhere get the dark tab style.
        internal static void HookGlobalTabThemeV167()
        {
            try
            {
                EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
                {
                    TabThemeV167.RegisterGlobal();
                    var w = s as Window;
                    if (w != null) ApplyTabThemeTreeV167(w);
                }));
                EventManager.RegisterClassHandler(typeof(TabControl), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => TabThemeV167.Apply(s as TabControl)));
            }
            catch { }
        }

        static void ApplyTabThemeTreeV167(DependencyObject d)
        {
            if (d == null) return;
            var tc = d as TabControl;
            if (tc != null) TabThemeV167.Apply(tc);
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) ApplyTabThemeTreeV167(VisualTreeHelper.GetChild(d, i));
        }
    }
}
