// v1.4.23: Global dark WPF Button ControlTemplate/Style so disabled buttons (IsEnabled == false) cleanly gray
// out with a dark muted background, subtle border, and readable dimmed foreground instead of WPF's default whiteout.
// v2.1.4: the disabled subtle border is drawn by an overlay Border inside a Grid, so disabling a button no longer adds
// 1px of border on each side (which grew every disabled button by 2px and pushed the search bar / mod list down).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class UiThemeV1423
    {
        public static readonly Color DisabledBgColor = Color.FromRgb(0x1B, 0x20, 0x2B);
        public static readonly Color DisabledBorderColor = Color.FromRgb(0x2E, 0x36, 0x47);
        public static readonly Color DisabledFgColor = Color.FromRgb(0x7A, 0x83, 0x96);
        public const double DisabledContentOpacity = 0.58;

        static Style cachedDarkButtonStyle;

        public static Style CreateDarkButtonStyle()
        {
            if (cachedDarkButtonStyle != null) return cachedDarkButtonStyle;
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Setter Property='SnapsToDevicePixels' Value='True'/>" +
                "<Setter Property='HorizontalContentAlignment' Value='Center'/>" +
                "<Setter Property='VerticalContentAlignment' Value='Center'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='Button'>" +
                "<Grid>" +
                "<Border x:Name='bd' CornerRadius='6' Background='{TemplateBinding Background}' " +
                "BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' " +
                "Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
                "<ContentPresenter x:Name='cp' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' " +
                "VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='True'/>" +
                "</Border>" +
                "<Border x:Name='disabledOutlineV214' CornerRadius='6' BorderThickness='1' BorderBrush='Transparent' IsHitTestVisible='False' SnapsToDevicePixels='True'/>" +
                "</Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='bd' Property='Opacity' Value='0.92'/>" +
                "</Trigger>" +
                "<Trigger Property='IsPressed' Value='True'>" +
                "<Setter TargetName='bd' Property='Opacity' Value='0.82'/>" +
                "</Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'>" +
                "<Setter TargetName='bd' Property='Background' Value='#FF1B202B'/>" +
                "<Setter TargetName='bd' Property='BorderBrush' Value='#FF2E3647'/>" +
                "<Setter TargetName='disabledOutlineV214' Property='BorderBrush' Value='#FF2E3647'/>" +
                "<Setter TargetName='bd' Property='TextElement.Foreground' Value='#FF7A8396'/>" +
                "<Setter TargetName='cp' Property='Opacity' Value='0.58'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value></Setter>" +
                "</Style>";
            cachedDarkButtonStyle = (Style)XamlReader.Parse(xaml);
            cachedDarkButtonStyle.Seal();
            return cachedDarkButtonStyle;
        }

        public static void ApplyGlobal()
        {
            try
            {
                if (Application.Current != null && Application.Current.Resources != null)
                    Application.Current.Resources[typeof(Button)] = CreateDarkButtonStyle();
            }
            catch { }
            ComboThemeV1424.ApplyGlobal();   // v1.4.24
        }

        public static void ApplyToWindow(Window w)
        {
            if (w == null) return;
            try
            {
                if (w.Resources != null && !w.Resources.Contains(typeof(Button)))
                    w.Resources[typeof(Button)] = CreateDarkButtonStyle();
            }
            catch { }
            ComboThemeV1424.ApplyToWindow(w);   // v1.4.24
            SelfTestWindowGuardV1423.Apply(w);
        }
    }
}
