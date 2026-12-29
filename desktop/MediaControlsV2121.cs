// v2.1.21 (Eric): vector transport controls that survive every play-state change, and one remembered
// volume / mute state shared by every media player in the app.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class MediaVolumeV2121
    {
        static readonly List<Action> listeners = new List<Action>();
        static bool loaded;
        static double volume = -1;   // < 0 = never set; each player keeps its own default
        static bool muted;
        static DispatcherTimer saveTimer;

        const double ThumbSize = 14;
        static ControlTemplate sliderTemplate;

        static ControlTemplate SliderTemplate()
        {
            if (sliderTemplate != null) return sliderTemplate;
            string xaml = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>"
                + "<Grid Background='Transparent'>"
                + "<Border Height='4' CornerRadius='2' Background='#3B455C' VerticalAlignment='Center'/>"
                + "<Track x:Name='PART_Track'>"
                + "<Track.DecreaseRepeatButton><RepeatButton Focusable='False' IsTabStop='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>"
                + "<Border Height='4' CornerRadius='2' Margin='0,0,-7,0' Background='#4F8CF0' VerticalAlignment='Center'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>"
                + "<Track.Thumb><Thumb Width='14' Height='14' Focusable='False'><Thumb.Template><ControlTemplate TargetType='Thumb'>"
                + "<Ellipse Fill='White' Stroke='#4F8CF0' StrokeThickness='2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>"
                + "</Track></Grid></ControlTemplate>";
            sliderTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            return sliderTemplate;
        }

        // Level under a horizontal position, measured the way the Track places the thumb center.
        public static double ValueAt(Slider s, double x, double width)
        {
            double span = width - ThumbSize;
            if (span <= 0) return s.Value;
            double f = Math.Max(0.0, Math.Min(1.0, (x - ThumbSize / 2) / span));
            return s.Minimum + f * (s.Maximum - s.Minimum);
        }

        // The one volume slider every media player uses: click anywhere to jump there, drag from anywhere.
        public static Slider MakeSlider(double fallback, double width, string tip)
        {
            var s = new Slider { Minimum = 0.0, Maximum = 1.0, Value = Volume(fallback), Width = width, Height = 20, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = tip, IsMoveToPointEnabled = true, SmallChange = 0.05, LargeChange = 0.1, Cursor = Cursors.Hand };
            try { s.Template = SliderTemplate(); } catch { }
            Action<MouseEventArgs> move = e => { s.Value = ValueAt(s, e.GetPosition(s).X, s.ActualWidth); };
            s.PreviewMouseLeftButtonDown += (o, e) => { move(e); s.CaptureMouse(); e.Handled = true; };
            s.PreviewMouseMove += (o, e) => { if (s.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) { move(e); e.Handled = true; } };
            s.PreviewMouseLeftButtonUp += (o, e) => { if (s.IsMouseCaptured) { s.ReleaseMouseCapture(); e.Handled = true; Flush(); } };
            return s;
        }
        static bool dirty;

        // Self-tests only touch disk through an explicit override file.
        static bool Persist { get { return !Program.SelfTestRunV1422 || UiPrefsV166.OverridePathForTest != null; } }

        static void Ensure()
        {
            if (loaded) return;
            loaded = true;
            if (!Persist) return;
            double v = UiPrefsV166.MediaVolumeV2121;
            volume = v < 0 ? -1 : Math.Min(1.0, v);
            muted = UiPrefsV166.MediaMutedV2121;
        }

        public static double Volume(double fallback) { Ensure(); return volume < 0 ? fallback : volume; }
        public static bool Muted { get { Ensure(); return muted; } }

        public static void Subscribe(Action a) { if (a != null && !listeners.Contains(a)) listeners.Add(a); }
        public static void Unsubscribe(Action a) { listeners.Remove(a); Flush(); }

        public static void Set(double v, bool mute)
        {
            Ensure();
            if (double.IsNaN(v)) v = volume < 0 ? MusicPreviewPlayerV161.DefaultVolume : volume;
            v = Math.Max(0.0, Math.Min(1.0, v));
            if (v == volume && mute == muted) return;
            volume = v; muted = mute;
            dirty = true;
            if (Program.SelfTestRunV1422) Flush();
            else
            {
                if (saveTimer == null)
                {
                    saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    saveTimer.Tick += delegate { Flush(); };
                }
                saveTimer.Stop(); saveTimer.Start();
            }
            foreach (var a in listeners.ToArray()) { try { a(); } catch { } }
        }

        public static void Flush()
        {
            if (saveTimer != null) saveTimer.Stop();
            if (!dirty) return;
            dirty = false;
            if (!Persist) return;
            UiPrefsV166.MediaVolumeV2121 = volume;
            UiPrefsV166.MediaMutedV2121 = muted;
        }

        public static void ReloadForTest(double unsetVolume, bool unsetMuted)
        {
            Flush();
            loaded = false; volume = unsetVolume; muted = unsetMuted;
        }
    }

    public static partial class SoundPlayerIconsV2117
    {
        public const double PrimarySizeV2121 = 42, SecondarySizeV2121 = 32;

        public static UIElement StopIcon(double size) { return MakeIcon("M 2,2 H 12 V 12 H 2 Z", size, Brushes.White); }
        public static UIElement RewindIcon(double size) { return MakeIcon("M 7,2 L 0,7 L 7,12 Z M 14,2 L 7,7 L 14,12 Z", size, Brushes.White); }
        public static UIElement ForwardIcon(double size) { return MakeIcon("M 0,2 L 7,7 L 0,12 Z M 7,2 L 14,7 L 7,12 Z", size, Brushes.White); }

        static Style transportStyle, primaryStyle;
        static Style TransportStyle(bool primary)
        {
            var have = primary ? primaryStyle : transportStyle;
            if (have != null) return have;
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(primary ? PrimarySizeV2121 / 2 : 6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, false);
            bd.AppendChild(cp);
            var tpl = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, ToolRevampV216.B(primary ? (byte)0x48 : (byte)0x33, primary ? (byte)0x86 : (byte)0x3C, primary ? (byte)0xEE : (byte)0x54), "bd"));
            tpl.Triggers.Add(hov);
            var dis = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            dis.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "bd"));
            tpl.Triggers.Add(dis);
            var st = new Style(typeof(Button));
            st.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            st.Seal();
            if (primary) primaryStyle = st; else transportStyle = st;
            return st;
        }

        // Own template with no padding, so the global button style can never clip an icon.
        public static void StyleTransportV2121(Button b, UIElement content, bool primary, bool wide)
        {
            b.Style = TransportStyle(primary);
            b.Content = content;
            double s = primary ? PrimarySizeV2121 : SecondarySizeV2121;
            b.MinWidth = primary ? s : 36; b.MinHeight = s;
            b.Width = wide ? double.NaN : (primary ? s : 36);
            b.Height = s;
            b.Padding = wide ? new Thickness(9, 0, 9, 0) : new Thickness(0);
            b.Margin = new Thickness(0, 0, 6, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Background = primary ? ToolRevampV216.Accent : ToolRevampV216.B(0x23, 0x29, 0x38);
            b.BorderBrush = primary ? ToolRevampV216.SelEdge : ToolRevampV216.B(0x3B, 0x45, 0x5C);
            b.BorderThickness = new Thickness(1);
            b.Foreground = Brushes.White;
        }

        public static StackPanel IconLabelV2121(UIElement icon, string text, bool iconAfter, Button owner)
        {
            var p = (System.Windows.Shapes.Path)icon;
            if (owner != null) p.SetBinding(System.Windows.Shapes.Shape.FillProperty, new Binding("Foreground") { Source = owner });
            var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = iconAfter ? new Thickness(0, 0, 6, 0) : new Thickness(6, 0, 0, 0) };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Tag = text };
            if (iconAfter) { sp.Children.Add(t); sp.Children.Add(p); }
            else { sp.Children.Add(p); sp.Children.Add(t); }
            return sp;
        }
    }

    public sealed partial class AlbumVideoPlayerV216
    {
        Action volSyncV2121;
        bool volApplyingV2121;
        public Slider VolumeForTestV2121 { get { return volume; } }

        void HookSharedVolumeV2121()
        {
            media.Volume = volume.Value;
            media.IsMuted = MediaVolumeV2121.Muted;
            UpdateMuteIcon();
            volSyncV2121 = delegate
            {
                if (disposed) return;
                Action apply = delegate
                {
                    if (disposed) return;
                    volApplyingV2121 = true;
                    try
                    {
                        volume.Value = MediaVolumeV2121.Volume(volume.Value);
                        media.Volume = volume.Value;
                        media.IsMuted = MediaVolumeV2121.Muted;
                        UpdateMuteIcon();
                    }
                    finally { volApplyingV2121 = false; }
                };
                if (Dispatcher.CheckAccess()) apply(); else Dispatcher.BeginInvoke(apply);
            };
            MediaVolumeV2121.Subscribe(volSyncV2121);
        }
    }
}
