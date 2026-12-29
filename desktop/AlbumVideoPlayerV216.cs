// v2.1.6 (Eric): built-in dark-themed video player for Switch clips and converted Smash replay videos.
// Uses WPF MediaElement (LoadedBehavior = Manual), no external DLLs. Stop() + Close() on window close so no file locks remain.
// v2.1.11 (Eric): vector transport controls - Previous video, Rewind -5s, Play/Pause (triangle / two bars), Fast-Forward +5s,
// Next video - plus a vector speaker mute toggle. Keyboard: Space play/pause, M mute, Left/Right seek -/+5s, PageUp/PageDown prev/next video.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    // v2.1.11: one entry of the player's playlist (videos of the current Album / Replays list, in list order).
    public sealed class AlbumPlaylistItemV2111
    {
        public AlbumEntryV211 Entry;
        public string Title = "";
        public Func<string> Resolve;   // returns a local file path (may download over USB / MTP / FTP); called on a background thread
    }

    public sealed partial class AlbumVideoPlayerV216 : Window
    {
        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }
        static readonly Brush Bg = B(0x10, 0x13, 0x1B);
        static readonly Brush PanelBg = B(0x1C, 0x22, 0x30);
        static readonly Brush Edge = B(0x3A, 0x45, 0x5C);
        static readonly Brush Fg = B(0xE8, 0xEE, 0xF8);
        static readonly Brush Accent = B(0x2F, 0x6F, 0xDB);
        static readonly Brush IconFg = B(0xF2, 0xF6, 0xFC);

        readonly MediaElement media;
        readonly Button playBtn, muteBtn, externalBtn, closeBtn, prevBtn, nextBtn, rewBtn, ffBtn;
        readonly System.Windows.Shapes.Path playIcon, muteIcon;
        readonly Slider seek, volume;
        readonly TextBlock timeText, errorText;
        readonly DispatcherTimer timer;
        bool playing, seeking, ended, disposed;
        string path;
        string titleBase;
        List<AlbumPlaylistItemV2111> playlist;
        int playlistIndex = -1;
        int loadSeq;

        public MediaElement MediaForTest { get { return media; } }
        public Button PlayButtonForTest { get { return playBtn; } }
        public Button MuteButtonForTest { get { return muteBtn; } }
        public Button PrevButtonForTest { get { return prevBtn; } }
        public Button NextButtonForTest { get { return nextBtn; } }
        public Button RewindButtonForTest { get { return rewBtn; } }
        public Button FastForwardButtonForTest { get { return ffBtn; } }
        public string PlayIconDataForTest { get { return playIcon.Data != null ? playIcon.Data.ToString(CultureInfo.InvariantCulture) : ""; } }
        public string MuteIconDataForTest { get { return muteIcon.Data != null ? muteIcon.Data.ToString(CultureInfo.InvariantCulture) : ""; } }
        public Slider SeekForTest { get { return seek; } }
        public string TimeTextForTest { get { return timeText.Text; } }
        public bool DisposedForTest { get { return disposed; } }
        public string PathForTest { get { return path; } }
        public int PlaylistIndexForTest { get { return playlistIndex; } }
        public int PlaylistCountForTest { get { return playlist != null ? playlist.Count : 0; } }
        public bool IsPlayingForTest { get { return playing; } }

        public const string PlayGeometryV2111 = "M 2,1 L 12,7 L 2,13 Z";
        public const string PauseGeometryV2111 = "M 2,1 L 5.2,1 L 5.2,13 L 2,13 Z M 8.8,1 L 12,1 L 12,13 L 8.8,13 Z";
        public const string SpeakerGeometryV2111 = "M 1,5 L 4,5 L 8,1.5 L 8,12.5 L 4,9 L 1,9 Z";
        public const string WavesGeometryV2111 = "M 9.6,4.6 C 10.9,5.9 10.9,8.1 9.6,9.4 M 11.3,2.8 C 13.6,5.1 13.6,8.9 11.3,11.2";
        public const string MuteXGeometryV2111 = "M 9.8,4.6 L 13.6,9.4 M 13.6,4.6 L 9.8,9.4";

        public AlbumVideoPlayerV216(Window owner, string path_, string title)
        {
            path = path_ ?? "";
            titleBase = title ?? System.IO.Path.GetFileName(path);
            Title = "Video Player \u2014 " + titleBase;
            Background = Bg;
            Foreground = Fg;
            Width = 860; Height = 560;
            MinWidth = 560; MinHeight = 340;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            if (owner != null && owner.IsVisible) { Owner = owner; try { Icon = owner.Icon; } catch { } }

            var root = new DockPanel();
            var bar = new DockPanel { Background = PanelBg, Margin = new Thickness(0), LastChildFill = true };
            var barBorder = new Border { Background = PanelBg, BorderBrush = Edge, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(8, 6, 8, 6), Child = bar };
            DockPanel.SetDock(barBorder, Dock.Bottom);
            root.Children.Add(barBorder);

            // v2.1.11: transport group |< <<  >  >> >|
            var transport = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            prevBtn = IconBtn(PrevGeometry(), "Previous video (PageUp)", false);
            prevBtn.Tag = "AlbumPlayerPrevV2111";
            prevBtn.Click += delegate { StepPlaylist(-1); };
            rewBtn = IconBtn(RewindGeometry(), "Rewind 5 seconds (Left)", false);
            rewBtn.Tag = "AlbumPlayerRewindV2111";
            rewBtn.Click += delegate { SeekBy(-5); };
            playBtn = IconBtn(Geometry.Parse(PlayGeometryV2111), "Play / Pause (Space)", true);
            playBtn.Tag = "AlbumPlayerPlayV2111";
            playIcon = (System.Windows.Shapes.Path)((Viewbox)playBtn.Content).Child;
            playBtn.Click += delegate { TogglePlay(); };
            ffBtn = IconBtn(ForwardGeometry(), "Fast-forward 5 seconds (Right)", false);
            ffBtn.Tag = "AlbumPlayerForwardV2111";
            ffBtn.Click += delegate { SeekBy(5); };
            nextBtn = IconBtn(NextGeometry(), "Next video (PageDown)", false);
            nextBtn.Tag = "AlbumPlayerNextV2111";
            nextBtn.Click += delegate { StepPlaylist(1); };
            transport.Children.Add(prevBtn);
            transport.Children.Add(rewBtn);
            transport.Children.Add(playBtn);
            transport.Children.Add(ffBtn);
            transport.Children.Add(nextBtn);
            DockPanel.SetDock(transport, Dock.Left);
            bar.Children.Add(transport);
            UpdatePlaylistButtons();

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

            volume = MediaVolumeV2121.MakeSlider(0.8, 90, "Volume");   // v2.1.21: same click-to-jump slider as the Sounds Manager
            volume.Margin = new Thickness(4, 0, 10, 0);
            volume.ValueChanged += delegate { if (volApplyingV2121) return; media.Volume = volume.Value; if (volume.Value > 0 && media.IsMuted) { media.IsMuted = false; UpdateMuteIcon(); } MediaVolumeV2121.Set(volume.Value, media.IsMuted); };
            DockPanel.SetDock(volume, Dock.Right);
            bar.Children.Add(volume);

            muteBtn = IconBtn(SpeakerGeometry(false), "Mute / Unmute (M)", false);
            muteBtn.Tag = "AlbumPlayerMuteV2111";
            muteIcon = (System.Windows.Shapes.Path)((Viewbox)muteBtn.Content).Child;
            muteBtn.Click += delegate { ToggleMute(); };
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
                ScrubbingEnabled = true, Volume = MediaVolumeV2121.Volume(0.8)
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
            media.MediaEnded += delegate { ended = true; playing = false; SetPlayIcon(false); UpdateTime(); };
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
                else if (e.Key == Key.Left) { SeekBy(-5); e.Handled = true; }
                else if (e.Key == Key.Right) { SeekBy(5); e.Handled = true; }
                else if (e.Key == Key.M) { ToggleMute(); e.Handled = true; }
                else if (e.Key == Key.PageUp) { StepPlaylist(-1); e.Handled = true; }
                else if (e.Key == Key.PageDown) { StepPlaylist(1); e.Handled = true; }
            };
            // Buttons take keyboard focus after a click; keep Space / arrows as player shortcuts instead of re-clicking the focused button.
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (!(Keyboard.FocusedElement is Button)) return;
                if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; }
                else if (e.Key == Key.Left) { SeekBy(-5); e.Handled = true; }
                else if (e.Key == Key.Right) { SeekBy(5); e.Handled = true; }
            };

            Loaded += delegate { LoadPath(path); };
            HookSharedVolumeV2121();
            Closed += delegate { DisposeMedia(); };
        }

        // ---------- v2.1.11 playlist ----------
        public void SetPlaylistV2111(List<AlbumPlaylistItemV2111> items, int index)
        {
            playlist = items;
            playlistIndex = (items != null && index >= 0 && index < items.Count) ? index : -1;
            UpdatePlaylistButtons();
        }

        void UpdatePlaylistButtons()
        {
            bool has = playlist != null && playlistIndex >= 0;
            prevBtn.IsEnabled = has && playlistIndex > 0;
            nextBtn.IsEnabled = has && playlistIndex < playlist.Count - 1;
            prevBtn.Opacity = prevBtn.IsEnabled ? 1.0 : 0.4;
            nextBtn.Opacity = nextBtn.IsEnabled ? 1.0 : 0.4;
        }

        void StepPlaylist(int delta)
        {
            if (playlist == null || playlistIndex < 0) return;
            int ni = playlistIndex + delta;
            if (ni < 0 || ni >= playlist.Count) return;
            var item = playlist[ni];
            playlistIndex = ni;
            UpdatePlaylistButtons();
            int seq = ++loadSeq;
            Title = "Video Player \u2014 " + item.Title;
            errorText.Visibility = Visibility.Collapsed;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string local = null;
                try { local = item.Resolve != null ? item.Resolve() : null; } catch { local = null; }
                string lp = local;
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (disposed || seq != loadSeq) return;
                        if (lp == null || !File.Exists(lp))
                        {
                            errorText.Text = "Could not load " + item.Title + ".";
                            errorText.Visibility = Visibility.Visible;
                            return;
                        }
                        try { media.Stop(); } catch { }
                        path = lp;
                        LoadPath(lp);
                    }));
                }
                catch { }
            });
        }

        void LoadPath(string p)
        {
            try
            {
                ended = false;
                errorText.Visibility = Visibility.Collapsed;
                media.Source = new Uri(System.IO.Path.GetFullPath(p));
                media.Play();
                playing = true;
                SetPlayIcon(true);
                timer.Start();
            }
            catch (Exception ex)
            {
                errorText.Text = "Could not open this video: " + ex.Message;
                errorText.Visibility = Visibility.Visible;
            }
        }

        // ---------- v2.1.11 vector icons ----------
        static Geometry PrevGeometry()
        {
            var g = Geometry.Parse("M 1,1.5 L 3,1.5 L 3,12.5 L 1,12.5 Z M 13,1.5 L 4,7 L 13,12.5 Z");
            g.Freeze(); return g;
        }
        static Geometry NextGeometry()
        {
            var g = Geometry.Parse("M 1,1.5 L 10,7 L 1,12.5 Z M 11,1.5 L 13,1.5 L 13,12.5 L 11,12.5 Z");
            g.Freeze(); return g;
        }
        static Geometry RewindGeometry()
        {
            var g = Geometry.Parse("M 7,1.5 L 0.5,7 L 7,12.5 Z M 13.5,1.5 L 7,7 L 13.5,12.5 Z");
            g.Freeze(); return g;
        }
        static Geometry ForwardGeometry()
        {
            var g = Geometry.Parse("M 0.5,1.5 L 7,7 L 0.5,12.5 Z M 7,1.5 L 13.5,7 L 7,12.5 Z");
            g.Freeze(); return g;
        }
        static Geometry SpeakerGeometry(bool muted)
        {
            var g = Geometry.Parse(SpeakerGeometryV2111 + " " + (muted ? MuteXGeometryV2111 : WavesGeometryV2111));
            g.Freeze(); return g;
        }

        Button IconBtn(Geometry geo, string tip, bool primary)
        {
            var p = new System.Windows.Shapes.Path
            {
                Data = geo, Stroke = IconFg, StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Fill = IconFg, SnapsToDevicePixels = true
            };
            // Speaker waves and the mute X are strokes only; filled shapes also get the fill.
            var vb = new Viewbox { Width = 18, Height = 18, Stretch = Stretch.Uniform, Child = p, IsHitTestVisible = false };
            var b = new Button
            {
                Content = vb, Width = 36, Height = 28, Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(2), Foreground = Fg,
                Background = primary ? Accent : Bg, BorderBrush = Edge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                ToolTip = tip, VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            return b;
        }

        void SetPlayIcon(bool isPlaying)
        {
            var g = Geometry.Parse(isPlaying ? PauseGeometryV2111 : PlayGeometryV2111);
            g.Freeze();
            playIcon.Data = g;
        }

        void UpdateMuteIcon()
        {
            muteIcon.Data = SpeakerGeometry(media.IsMuted);
        }

        void ToggleMute()
        {
            try { media.IsMuted = !media.IsMuted; UpdateMuteIcon(); MediaVolumeV2121.Set(volume.Value, media.IsMuted); } catch { }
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
                if (playing) { media.Pause(); playing = false; SetPlayIcon(false); }
                else
                {
                    if (ended) { media.Position = TimeSpan.Zero; ended = false; }
                    media.Play(); playing = true; SetPlayIcon(true);
                }
            }
            catch { }
        }

        void SeekBy(double delta)
        {
            double cur = 0;
            try { cur = media.Position.TotalSeconds; } catch { }
            SeekTo(cur + delta);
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
            MediaVolumeV2121.Unsubscribe(volSyncV2121);
            try { timer.Stop(); } catch { }
            try { media.Stop(); } catch { }
            try { media.Close(); } catch { }
            try { media.Source = null; } catch { }
        }
    }
}
