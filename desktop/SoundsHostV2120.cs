// v2.1.20: wires the per-mod sound view, real sound counts and safe playback into Sounds Mod Manager.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public sealed partial class ToolRevampHostV216
    {
        sealed class CountTarget { public ListBoxItem Li; public TextBlock Tb; public string Prefix; public string Path; }
        readonly List<CountTarget> labelTargetsV2120 = new List<CountTarget>();
        static readonly Dictionary<string, string> countsV2120 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static Border RowThumbV2120(ListBoxItem li)
        {
            var row = li != null ? li.Content as DockPanel : null;
            return row == null ? null : row.Children.OfType<Border>().FirstOrDefault(SoundsThumbV2120.IsManaged);
        }

        public Border CardForTestV2120(ListBoxItem li) { Border c; return cards.TryGetValue(li, out c) ? c : null; }

        bool WantsCountV2120(ListBoxItem li) { return OpenSoundsV2120 != null && li != null && (li.Tag is SfxEntryV217 || li.Tag is StageModEntryV160); }

        string CountTextV2120(ListBoxItem li, string fallback)
        {
            if (OpenSoundsV2120 == null) return fallback;
            string v;
            lock (countsV2120) if (countsV2120.TryGetValue(ModPathOfV217(li) ?? "", out v) && v.Length > 0) return v;
            return fallback;
        }

        void TrackCountV2120(ListBoxItem li, TextBlock tb, string prefix)
        {
            if (!WantsCountV2120(li)) return;
            labelTargetsV2120.Add(new CountTarget { Li = li, Tb = tb, Prefix = prefix, Path = ModPathOfV217(li) ?? "" });
        }

        static void SetCount(CountTarget t, string v)
        {
            if (string.IsNullOrEmpty(v)) return;
            t.Tb.Text = t.Prefix == null ? v : t.Prefix + "   " + v;
        }

        void CountRowV2120(ListBoxItem li)
        {
            if (OpenSoundsV2120 == null) return;
            var tb = RowThumbV2120(li);
            var row = li.Content as DockPanel;
            if (tb != null && !(li.Tag is StageModEntryV160) && Convert.ToString(row.Uid) != "v2120") { row.Uid = "v2120"; AttachThumbPreviewV2110(tb, li); }
            if (!WantsCountV2120(li) || row == null) return;
            var txt = row.Children.OfType<TextBlock>().LastOrDefault();
            if (txt == null) return;
            var t = new CountTarget { Li = li, Tb = txt, Prefix = txt.Text, Path = ModPathOfV217(li) ?? "" };
            labelTargetsV2120.Add(t);
            SetCount(t, CountTextV2120(li, ""));
        }

        void FillCountsV2120()
        {
            if (labelTargetsV2120.Count == 0) return;
            var targets = labelTargetsV2120.ToList();
            labelTargetsV2120.Clear();
            var ui = Host.Dispatcher;
            Action work = () =>
            {
                foreach (var g in targets.GroupBy(t => t.Path, StringComparer.OrdinalIgnoreCase))
                {
                    string v = SoundsScanCacheV2123.CountLabel(g.Key);
                    lock (countsV2120) countsV2120[g.Key] = v;
                    var grp = g.ToList();
                    Action apply = () =>
                    {
                        foreach (var t in grp) SetCount(t, v);
                        var sel = SelectedItem();
                        if (sel != null && grp.Any(t => ReferenceEquals(t.Li, sel))) UpdatePane();
                    };
                    if (ui.CheckAccess()) apply();
                    else try { ui.BeginInvoke(DispatcherPriority.Background, apply); } catch { }
                }
            };
            if (Program.SelfTestRunV1422 || FastV2123) work();
            else ThreadPool.QueueUserWorkItem(delegate { try { work(); } catch { } });
        }

        Button MakeSoundsButtonV2120(ListBoxItem li)
        {
            var b = new Button { Content = "Sounds", Tag = "ManagerSoundsV2120", Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(0, 3, 5, 0), Focusable = false };
            MainListButtonStyleV2118.Apply(b, "default");
            b.ToolTip = "Open every sound in this mod, including each voice line or effect packed inside one file.";
            var item = li;
            b.Click += delegate { try { if (OpenSoundsV2120 != null) OpenSoundsV2120(item); } catch (Exception ex) { status.Text = "Could not open sounds: " + ex.Message; } };
            b.PreviewMouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.PreviewMouseLeftButtonUp += (s, e) => { e.Handled = true; b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            return b;
        }
    }

    public partial class MainWindow
    {
        public SoundSubmenuV2120 SoundViewV2120;
        Grid SoundViewHostV2120;
        TabControl SoundViewTabsV2120;
        Window soundWinV2120;
        MusicPreviewPlayerV161 soundPlayerV2120;
        ImageSource SoundViewThumbV2120;
        SoundDecodeCacheV2120 mainSoundCacheV2120;
        int mainSoundGenV2120;

        // One card per mod: voice + SFX groups (or several fighters) of the same mod folder are merged.
        internal static List<SfxEntryV217> MergeSfxPerModV2120(List<SfxEntryV217> items)
        {
            var res = new List<SfxEntryV217>();
            foreach (var g in items.GroupBy(x => x.ModPath ?? "", StringComparer.OrdinalIgnoreCase))
            {
                var l = g.ToList();
                if (l.Count == 1) { res.Add(l[0]); continue; }
                var f0 = l.FirstOrDefault(x => SoundAudioDiscoveryV2118.IsPlayableAudioFile(x.SampleFile)) ?? l[0];
                var cf = l.FirstOrDefault(x => x.InConflict);
                var cats = l.Select(x => x.Category).Where(c => c.Length > 0).Distinct().ToList();
                string cat = cats.Count == 2 && cats.All(c => c.StartsWith("Fighter ", StringComparison.Ordinal)) ? "Fighter " + string.Join(" + ", cats.Select(c => c.Substring(8)).ToArray()) : string.Join(" + ", cats.ToArray());
                res.Add(new SfxEntryV217
                {
                    ModName = f0.ModName, ModPath = f0.ModPath, Category = cat, Fighter = f0.Fighter,
                    Slot = f0.Slot.Length > 0 ? f0.Slot : (l.Select(x => x.Slot).FirstOrDefault(s => s.Length > 0) ?? ""),
                    Key = cf != null ? cf.Key : f0.Key, SampleFile = f0.SampleFile, FileCount = l.Sum(x => x.FileCount),
                    Enabled = f0.Enabled, InConflict = cf != null, Winner = cf != null ? cf.Winner : f0.Winner, BundledModel = l.Any(x => x.BundledModel)
                });
            }
            return res;
        }

        void ResetSoundViewV2120(Window win, MusicPreviewPlayerV161 mp)
        {
            SoundDecodeCacheV2120.ExePathProvider = VgmstreamV1514.ExePath;
            SoundViewV2120 = null; SoundViewHostV2120 = null; SoundViewTabsV2120 = null;
            soundWinV2120 = win; soundPlayerV2120 = mp;
            if (Program.SelfTestRunV1422) SoundsThumbV2120.ClearCache();
            var cache = new SoundDecodeCacheV2120();
            mainSoundCacheV2120 = cache;
            if (!Program.SelfTestRunV1422) ThreadPool.QueueUserWorkItem(delegate { SoundDecodeCacheV2120.SweepOld(); });
            KeyEventHandler keys = (s, e) =>
            {
                if (SoundViewV2120 != null && ReferenceEquals(soundWinV2120, win))
                {
                    SoundViewV2120.OnKey(s, e);
                    if (!e.Handled && e.Key == Key.Delete && !(Keyboard.FocusedElement is TextBox)) e.Handled = true;   // never uninstall from inside the sound view
                    if (!e.Handled && e.Key == Key.Enter) e.Handled = true;
                }
            };
            win.PreviewKeyDown += keys;
            win.Closed += (s, e) =>
            {
                mainSoundGenV2120++;
                if (ReferenceEquals(soundWinV2120, win)) { CloseSoundViewV2120(); SoundViewHostV2120 = null; SoundViewTabsV2120 = null; soundWinV2120 = null; soundPlayerV2120 = null; SoundViewThumbV2120 = null; }
                try { mp.StopAndClose(); } catch { }
                cache.Dispose();
            };
        }

        bool EnsureDecoderV2120(Window win)
        {
            if (SoundDecodeCacheV2120.Available) return true;
            if (Program.SelfTestRunV1422) return false;
            if (!ConfirmV1514(win, "Audio preview needs vgmstream-cli, which is not bundled. Download the official vgmstream-win64.zip from GitHub (vgmstream/vgmstream) into tools/vgmstream/?")) return false;
            string msg = DownloadVgmstreamV1514();
            if (!VgmstreamV1514.Installed) try { AppendLog(msg); } catch { }
            return VgmstreamV1514.Installed;
        }

        void OpenSoundViewV2120(ToolRevampHostV216 host, ListBoxItem li, string preferFile, bool autoplay)
        {
            if (host == null || li == null || SoundViewHostV2120 == null) return;
            CloseSoundViewV2120();
            mainSoundGenV2120++;
            var m = li.Tag as BgmTrackV1514;
            string pref = preferFile ?? "";
            if (m != null) pref = m.FilePath ?? "";
            else if (li.Tag is SfxEntryV217) pref = "";   // whole mod: let voice lines lead
            var win = soundWinV2120;
            string path = host.ModPathOfV217(li);
            if ((string.IsNullOrEmpty(path) || !Directory.Exists(path)) && m != null && !string.IsNullOrEmpty(m.FilePath)) path = GuessModDirV2120(m.FilePath);
            if (FtpSoundEditV223.IsMirrorPath(path))   // v2.2.4: download only this mod's sound files over Wi-Fi FTP
            {
                try { PageLoadBarV221.Begin(win, 0); } catch { }
                string ftpErrV224 = FtpSoundEditV223.EnsureMod(path);
                try { PageLoadBarV221.End(win); } catch { }
                if (ftpErrV224.Length > 0) host.HoldStatusV2121(ftpErrV224);
            }
            var v = new SoundSubmenuV2120(host.ModNameOfV217(li), path, pref, SoundsThumbV2120.SourceOf(ToolRevampHostV216.RowThumbV2120(li)), soundPlayerV2120, () => EnsureDecoderV2120(win), CloseSoundViewV2120);
            SoundViewV2120 = v;
            if (SoundsThumbV2120.MirrorOf(ToolRevampHostV216.RowThumbV2120(li)) != null) v.FrameArtLikeMainListV2121();
            v.EnableActionsV2121(MakeSoundActionsV2121(host, win, v.ModName));
            v.Attach();
            SoundViewTabsV2120.Visibility = Visibility.Collapsed;
            SoundViewHostV2120.Children.Add(v.Root);
            v.Load(autoplay);
            try { if (!Program.SelfTestRunV1422) v.BackButton.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { if (!v.Closed) v.BackButton.Focus(); })); } catch { }
        }

        static string GuessModDirV2120(string file)
        {
            try
            {
                var d = new DirectoryInfo(Path.GetDirectoryName(file));
                while (d != null && d.Parent != null)
                {
                    string p = d.Parent.Name.ToLowerInvariant();
                    if (p == "mods" || p == "disabled_mods") return d.FullName;
                    d = d.Parent;
                }
                return Path.GetDirectoryName(file);
            }
            catch { return ""; }
        }

        public void CloseSoundViewV2120()
        {
            var v = SoundViewV2120;
            SoundViewV2120 = null;
            if (v == null) return;
            v.Close();
            if (SoundViewHostV2120 != null) SoundViewHostV2120.Children.Remove(v.Root);
            if (SoundViewTabsV2120 != null) SoundViewTabsV2120.Visibility = Visibility.Visible;
        }

        void PlayBestSoundV2120(Window win, MusicPreviewPlayerV161 mp, string modName, string display, string audioPath)
        {
            int gen = ++mainSoundGenV2120;
            mp.StopAndClose();
            mp.SetSourceV2120(SoundViewThumbV2120);
            SoundViewThumbV2120 = null;
            string ext = SoundBankV2120.ExtOf(audioPath);
            if (string.IsNullOrEmpty(audioPath) || !File.Exists(audioPath)) { mp.NowPlayingText.Text = "No playable audio in this mod" + (string.IsNullOrEmpty(display) ? "" : " (" + display + ")"); return; }
            if (!SoundAudioDiscoveryV2118.IsPlayableAudioFile(audioPath)) { mp.NowPlayingText.Text = "Unsupported format: " + ext; return; }
            if (!SoundBankV2120.IsNative(audioPath) && !SoundDecodeCacheV2120.Available)
            {
                mp.NowPlayingText.Text = "Cannot play " + display + ": vgmstream-cli is not installed (needed to decode " + ext + ")";
                if (!EnsureDecoderV2120(win)) return;
            }
            // Keep the in-place cache small: long music decodes are large.
            var old = mainSoundCacheV2120;
            var cache = new SoundDecodeCacheV2120();
            mainSoundCacheV2120 = cache;
            if (old != null) old.Dispose();
            EventHandler onWin = null;
            onWin = (s, e) => { win.Closed -= onWin; cache.Dispose(); };
            if (lastHandlerV2120 != null) win.Closed -= lastHandlerV2120;
            lastHandlerV2120 = onWin;
            win.Closed += onWin;
            mp.NowPlayingText.Text = "Loading " + display + "\u2026";
            Action work = () =>
            {
                string wav = "", err = ""; SoundEntryV2120 pick = null;
                try
                {
                    var es = SoundBankV2120.ForFile(audioPath);
                    pick = cache.Pick(es, audioPath, out wav, out err);
                }
                catch (Exception ex) { err = ex.Message; }
                Action done = () =>
                {
                    if (gen != mainSoundGenV2120) return;
                    if (pick == null) { mp.NowPlayingText.Text = "Cannot play " + display + (err.Length > 0 ? ": " + err : " (no playable audio in " + Path.GetFileName(audioPath) + ")"); return; }
                    string label = pick.ContainerCount > 1 ? modName + " - " + pick.Name : display;
                    if (!mp.OpenKeptV2120(wav, label)) mp.NowPlayingText.Text = "Could not play " + display + " (decoded audio could not be opened)";
                };
                if (win.Dispatcher.CheckAccess()) done();
                else try { win.Dispatcher.BeginInvoke(done); } catch { }
            };
            if (Program.SelfTestRunV1422) work();
            else ThreadPool.QueueUserWorkItem(delegate { work(); });
        }
        EventHandler lastHandlerV2120;
    }
}
