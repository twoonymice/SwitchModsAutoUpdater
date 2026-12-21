// v1.4.24: global dark ComboBox + ComboBoxItem styling (closed box, dropdown popup, items, hover/selected,
// disabled). Fixes the ARCropolis profile/workspace dropdown showing light gray text on the default white WPF
// toggle/popup background. Uses the same dark palette as the v1.4.7 Status filter dropdown (#1C2230 / #E8EEF8).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Documents;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class ComboThemeV1424
    {
        public static readonly Color ComboBgColor = Color.FromRgb(0x1C, 0x22, 0x30);
        public static readonly Color ComboFgColor = Color.FromRgb(0xE8, 0xEE, 0xF8);
        public static readonly Color ComboHoverColor = Color.FromRgb(0x2B, 0x3A, 0x55);
        public static readonly Color ComboBorderColor = Color.FromRgb(0x3A, 0x45, 0x5C);
        public static readonly Color ComboDisabledBgColor = Color.FromRgb(0x17, 0x1B, 0x24);
        public static readonly Color ComboDisabledFgColor = Color.FromRgb(0x7A, 0x83, 0x96);
        public static readonly Color ComboDisabledBorderColor = Color.FromRgb(0x2E, 0x36, 0x47);

        static Style cachedComboStyle;
        static Style cachedItemStyle;
        static bool classHandlerInstalled = false;

        const string ItemXaml =
            "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBoxItem'>" +
            "<Setter Property='Background' Value='#FF1C2230'/>" +
            "<Setter Property='Foreground' Value='#FFE8EEF8'/>" +
            "<Setter Property='Padding' Value='8,3,8,3'/>" +
            "<Setter Property='BorderThickness' Value='0'/>" +
            "<Setter Property='SnapsToDevicePixels' Value='True'/>" +
            "<Setter Property='Template'><Setter.Value>" +
            "<ControlTemplate TargetType='ComboBoxItem'>" +
            "<Border x:Name='Bd' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
            "<ContentPresenter VerticalAlignment='Center'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsHighlighted' Value='True'>" +
            "<Setter TargetName='Bd' Property='Background' Value='#FF2B3A55'/>" +
            "<Setter Property='TextElement.Foreground' Value='#FFFFFFFF'/>" +
            "</Trigger>" +
            "<Trigger Property='IsSelected' Value='True'>" +
            "<Setter TargetName='Bd' Property='Background' Value='#FF2B3A55'/>" +
            "</Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'>" +
            "<Setter TargetName='Bd' Property='Background' Value='#FF171B24'/>" +
            "<Setter Property='TextElement.Foreground' Value='#FF7A8396'/>" +
            "</Trigger>" +
            "</ControlTemplate.Triggers>" +
            "</ControlTemplate>" +
            "</Setter.Value></Setter>" +
            "</Style>";

        const string ComboXaml =
            "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>" +
            "<Setter Property='Background' Value='#FF1C2230'/>" +
            "<Setter Property='Foreground' Value='#FFE8EEF8'/>" +
            "<Setter Property='BorderBrush' Value='#FF3A455C'/>" +
            "<Setter Property='BorderThickness' Value='1'/>" +
            "<Setter Property='SnapsToDevicePixels' Value='True'/>" +
            "<Setter Property='Template'><Setter.Value>" +
            "<ControlTemplate TargetType='ComboBox'>" +
            "<Grid>" +
            "<ToggleButton Focusable='False' ClickMode='Press' " +
            "IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>" +
            "<ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>" +
            "<Border x:Name='tb' Background='#FF1C2230' BorderBrush='#FF3A455C' BorderThickness='1' CornerRadius='4'>" +
            "<Path x:Name='arrow' Data='M0,0 L8,0 L4,5 Z' Fill='#FFE8EEF8' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,8,0'/>" +
            "</Border>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='tb' Property='BorderBrush' Value='#FF5B6B8A'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'>" +
            "<Setter TargetName='tb' Property='Background' Value='#FF171B24'/>" +
            "<Setter TargetName='tb' Property='BorderBrush' Value='#FF2E3647'/>" +
            "<Setter TargetName='arrow' Property='Fill' Value='#FF7A8396'/>" +
            "</Trigger>" +
            "</ControlTemplate.Triggers>" +
            "</ControlTemplate></ToggleButton.Template>" +
            "</ToggleButton>" +
            "<ContentPresenter x:Name='sel' Margin='8,0,22,0' VerticalAlignment='Center' IsHitTestVisible='False' " +
            "Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' " +
            "ContentTemplateSelector='{TemplateBinding ItemTemplateSelector}' TextElement.Foreground='#FFE8EEF8'/>" +
            "<TextBox x:Name='PART_EditableTextBox' Margin='4,1,22,1' Padding='4,0,0,0' VerticalContentAlignment='Center' " +
            "Background='#FF1C2230' Foreground='#FFE8EEF8' CaretBrush='#FFE8EEF8' BorderThickness='0' Visibility='Hidden' " +
            "Focusable='True' IsReadOnly='{TemplateBinding IsReadOnly}'/>" +
            "<Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False' PopupAnimation='None' " +
            "IsOpen='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}}'>" +
            "<Border Background='#FF1C2230' BorderBrush='#FF3A455C' BorderThickness='1' CornerRadius='4' " +
            "MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}'>" +
            "<ScrollViewer Background='Transparent' SnapsToDevicePixels='True'>" +
            "<ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>" +
            "</ScrollViewer></Border>" +
            "</Popup>" +
            "</Grid>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsEditable' Value='True'>" +
            "<Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/>" +
            "<Setter TargetName='sel' Property='Visibility' Value='Hidden'/>" +
            "</Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'>" +
            "<Setter TargetName='sel' Property='TextElement.Foreground' Value='#FF7A8396'/>" +
            "</Trigger>" +
            "</ControlTemplate.Triggers>" +
            "</ControlTemplate>" +
            "</Setter.Value></Setter>" +
            "</Style>";

        public static Style CreateItemStyle()
        {
            if (cachedItemStyle == null) { cachedItemStyle = (Style)XamlReader.Parse(ItemXaml); cachedItemStyle.Seal(); }
            return cachedItemStyle;
        }

        public static Style CreateComboStyle()
        {
            if (cachedComboStyle == null)
            {
                var st = (Style)XamlReader.Parse(ComboXaml);
                st.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, CreateItemStyle()));
                st.Seal();
                cachedComboStyle = st;
            }
            return cachedComboStyle;
        }


        // Dark styling for one ComboBox (explicit, so it wins over local light Foreground/Background values).
        public static void ApplyToCombo(ComboBox cb)
        {
            if (cb == null) return;
            try
            {
                cb.Style = CreateComboStyle();
                cb.ClearValue(Control.ForegroundProperty);
                cb.ClearValue(Control.BackgroundProperty);
                cb.ClearValue(Control.BorderBrushProperty);
                cb.Foreground = new SolidColorBrush(ComboFgColor);
                cb.Background = new SolidColorBrush(ComboBgColor);
                cb.BorderBrush = new SolidColorBrush(ComboBorderColor);
                TextElement.SetForeground(cb, new SolidColorBrush(ComboFgColor));
                if (cb.ItemContainerStyle == null) cb.ItemContainerStyle = CreateItemStyle();
            }
            catch { }
        }

        static void AddStyles(ResourceDictionary res)
        {
            if (res == null) return;
            if (!res.Contains(typeof(ComboBoxItem))) res[typeof(ComboBoxItem)] = CreateItemStyle();
            if (!res.Contains(typeof(ComboBox))) res[typeof(ComboBox)] = CreateComboStyle();
        }

        public static void ApplyGlobal()
        {
            if (!classHandlerInstalled)
            {
                classHandlerInstalled = true;
                try
                {
                    EventManager.RegisterClassHandler(typeof(ComboBox), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) =>
                    {
                        ApplyToCombo(s as ComboBox);
                               try { if (Application.Current != null) AddStyles(Application.Current.Resources); } catch { }   // v1.4.24: register app-wide once the Application exists
                    }), true);
                }
                catch { }
            }
            try { if (Application.Current != null) AddStyles(Application.Current.Resources); } catch { }
        }

        public static void ApplyToWindow(Window w)
        {
            if (w == null) return;
            try { AddStyles(w.Resources); } catch { }
        }
    }
}
