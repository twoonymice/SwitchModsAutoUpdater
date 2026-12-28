// v2.1.6 (Eric): built-in dark-themed video player for Switch clips and converted Smash replay videos.
// Uses WPF MediaElement (LoadedBehavior = Manual), no external DLLs. Stop() + Close() on window close so no file locks remain.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed class AlbumVideoPlayerV216 : Window
    {
        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        static readonly Brush Bg = B(0x10, 0x13, 0x1B);
        static readonly Brush PanelBg = B(0x1C, 0x22, 0x30);
        static readonly Brush Edge = B(0x3A, 0x45, 0x5C);
        static readonly Brush Fg = B(0xE8, 0xEE, 0xF8);
        static readonly Brush Accent = B(0x2F, 0x6F, 0xDB);

        readonly string path;
        readonly MediaElement media;
        readonly Button playBtn, muteBtn, externalBtn, closeBtn;
        readonly Slider seek, volume;
        readonly TextBlock timeText, errorText;
        readonly DispatcherTimer timer;
        bool playing, seeking, ended, disposed;

        public MediaElement MediaForTest { get { return media; } }
        public Button PlayButtonForTest { get { return playBtn; } }
        public Slider SeekForTest { get { return seek; } }
        public string TimeTextForTest { get { return timeText.Text; } }
        public bool DisposedForTest { get { return disposed; } }
        public string PathForTest { get { return path; } }

        public AlbumVideoPlayerV216(Window owner, string path_, string title)
        {
            path = path_ ?? "";
            Title = "Video Player \u2014 " + (title ?? Path.GetFileName(path));
            Background = Bg;
            Foreground = Fg;
            Width = 860; Height = 560;
            MinWidth = 520; MinHeight = 340;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            if (owner != null && owner.IsVisible) { Owner = owner; try { Icon = owner.Icon; } catch { } }

            var root = new DockPanel();
            var bar = new DockPanel { Background = PanelBg, Margin = new Thickness(0), LastChildFill = true };
            var barBorder = new Border { Background = PanelBg, BorderBrush = Edge, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(8, 6, 8, 6), Child = bar };
            DockPanel.SetDock(barBorder, Dock.Bottom);
            root.Children.Add(barBorder);

            playBtn = Btn("\u25B6 Play", true);
            playBtn.MinWidth = 84;
            playBtn.Click += delegate { TogglePlay(); };
            DockPanel.SetDock(playBtn, Dock.Left);
            bar.Children.Add(playBtn);

            timeText = new TextBlock { Text = "0:00 / 0:00", Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0), MinWidth = 92, FontFamily = new FontFamily("Consolas") };
            DockPanel.SetDock(timeText, Dock.Left);
            bar.Children.Add(timeText);

            closeBtn = Btn("Close", false);
            closeBtn.Click += delegate { Close(); };
            DockPanel.SetDock(closeBtn, Dock.Right);
            bar.Children.Add(closeBtn);

            externalBtn = Btn("Open in Windows Player", false);
            externalBtn.ToolTip = "Open this video in the default Windows video player.";
            externalBtn.Click += delegate { OpenExternal(); };
            DockPanel.SetDock(externalBtn, Dock.Right);
            bar.Children.Add(externalBtn);

            volume = new Slider { Minimum = 0, Maximum = 1, Value = 0.8, Width = 80, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0), ToolTip = "Volume" };
            volume.ValueChanged += delegate { media.Volume = volume.Value; if (volume.Value > 0 && media.IsMuted) { media.IsMuted = false; muteBtn.Content = "Mute"; } };
            DockPanel.SetDock(volume, Dock.Right);
            bar.Children.Add(volume);

            muteBtn = Btn("Mute", false);
            muteBtn.Click += delegate { media.IsMuted = !media.IsMuted; muteBtn.Content = media.IsMuted ? "Unmute" : "Mute"; };
            DockPanel.SetDock(muteBtn, Dock.Right);
            bar.Children.Add(muteBtn);

            seek = new Slider { Minimum = 0, Maximum = 1, Value = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0), IsMoveToPointEnabled = true, ToolTip = "Seek" };
            seek.PreviewMouseLeftButtonDown += delegate { seeking = true; };
            seek.PreviewMouseLeftButtonUp += delegate { seeking = false; SeekTo(seek.Value); };
            seek.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                if (seeking) timeText.Text = Fmt(TimeSpan.FromSeconds(e.NewValue)) + " / " + Fmt(Duration());
            };
            bar.Children.Add(seek);

            var videoHost = new Grid { Background = Brushes.Black };
            media = new MediaElement
            {
                LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Stretch = Stretch.Uniform,
                ScrubbingEnabled = true, Volume = 0.8
            };
            videoHost.Children.Add(media);
            errorText = new TextBlock
            {
                Text = "", Foreground = Fg, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20), Visibility = Visibility.Collapsed
            };
            videoHost.Children.Add(errorText);
            root.Children.Add(videoHost);
            Content = root;

            media.MediaOpened += delegate
            {
                seek.Maximum = Math.Max(0.1, Duration().TotalSeconds);
                UpdateTime();
            };
            media.MediaEnded += delegate { ended = true; playing = false; playBtn.Content = "\u25B6 Play"; UpdateTime(); };
            media.MediaFailed += delegate(object s, ExceptionRoutedEventArgs e)
            {
                errorText.Text = "This video could not be played in the built-in player (" + (e.ErrorException != null ? e.ErrorException.Message : "unsupported format") + ").\nUse \"Open in Windows Player\" instead.";
                errorText.Visibility = Visibility.Visible;
            };

            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += delegate { if (!seeking) UpdateTime(); };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; }
                else if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                else if (e.Key == Key.Left) { SeekTo(Math.Max(0, media.Position.TotalSeconds - 5)); e.Handled = true; }
                else if (e.Key == Key.Right) { SeekTo(media.Position.TotalSeconds + 5); e.Handled = true; }
            };

            Loaded += delegate
            {
                try
                {
                    media.Source = new Uri(Path.GetFullPath(path));
                    media.Play();
                    playing = true;
                    playBtn.Content = "\u275A\u275A Pause";
                    timer.Start();
                }
                catch (Exception ex)
                {
                    errorText.Text = "Could not open this video: " + ex.Message;
                    errorText.Visibility = Visibility.Visible;
                }
            };
            Closed += delegate { DisposeMedia(); };
        }

        Button Btn(string text, bool primary)
        {
            return new Button
            {
                Content = text, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 4, 10, 4), Foreground = Fg,
                Background = primary ? Accent : Bg, BorderBrush = Edge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
        }

        TimeSpan Duration()
        {
            try { return media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan : TimeSpan.Zero; } catch { return TimeSpan.Zero; }
        }

        public static string Fmt(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            if (t.TotalHours >= 1) return ((int)t.TotalHours).ToString(CultureInfo.InvariantCulture) + ":" + t.Minutes.ToString("00", CultureInfo.InvariantCulture) + ":" + t.Seconds.ToString("00", CultureInfo.InvariantCulture);
            return t.Minutes.ToString(CultureInfo.InvariantCulture) + ":" + t.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }

        void UpdateTime()
        {
            timeText.Text = Fmt(media.Position) + " / " + Fmt(Duration());
            if (!seeking) seek.Value = Math.Min(seek.Maximum, Math.Max(0, media.Position.TotalSeconds));
        }

        void TogglePlay()
        {
            try
            {
                if (playing) { media.Pause(); playing = false; playBtn.Content = "\u25B6 Play"; }
                else
                {
                    if (ended) { media.Position = TimeSpan.Zero; ended = false; }
                    media.Play(); playing = true; playBtn.Content = "\u275A\u275A Pause";
                }
            }
            catch { }
        }

        void SeekTo(double seconds)
        {
            try
            {
                double max = Duration().TotalSeconds;
                if (max > 0 && seconds > max) seconds = max;
                media.Position = TimeSpan.FromSeconds(Math.Max(0, seconds));
                ended = false;
                UpdateTime();
            }
            catch { }
        }

        void OpenExternal()
        {
            try { Process.Start(path); }
            catch (Exception ex)
            {
                errorText.Text = "Could not open the Windows player: " + ex.Message;
                errorText.Visibility = Visibility.Visible;
            }
        }

        void DisposeMedia()
        {
            if (disposed) return;
            disposed = true;
            try { timer.Stop(); } catch { }
            try { media.Stop(); } catch { }
            try { media.Close(); } catch { }
            try { media.Source = null; } catch { }
        }
    }
}
