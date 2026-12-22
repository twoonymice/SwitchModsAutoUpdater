// v1.5.14 round two UI: Music Tracks, Sysmodule RAM, Hekate Boot Menu, Wi-Fi Safe Mode, Album Import, Tray mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        internal void AddRound2ToolsV1514(ContextMenu cm)
        {
            Action<string, Action> add = (label, act) => { var mi = new MenuItem { Header = label }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            cm.Items.Add(new Separator());
            add("Smash Music Tracks (.nus3audio)…", () => ShowToolWindowV1514(BuildMusicDialogV1514()));
            add("Sysmodule RAM Budget & boot2.flag…", () => ShowToolWindowV1514(BuildSysmoduleDialogV1514()));
            add("Hekate Boot Menu Editor…", () => ShowToolWindowV1514(BuildHekateDialogV1514()));
            add("Wi-Fi Safe Mode…", () => ShowToolWindowV1514(BuildWifiSafeDialogV1514()));
            add("Import Screenshots & Clips (Album)…", () => ShowToolWindowV1514(BuildAlbumDialogV1514()));
            cm.Items.Add(new Separator());
            var tray = new MenuItem { Header = "Minimize to System Tray & Check for Updates", IsCheckable = true, IsChecked = TraySettingV1514.Load() };
            tray.Click += (s, e) => SetTrayModeV1514(tray.IsChecked);
            cm.Items.Add(tray);
        }

        string ToolRootOrWarnV1514(TextBlock status)
        {
            string root = ToolSdRootV1514();
            if (root.Length == 0 && status != null) status.Text = "Connect the Switch SD card (USB Tools) to use this tool. Wi-Fi FTP is read-only here.";
            return root;
        }

        // ---------- 7. Music ----------
        public Window BuildMusicDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Smash Music Tracks", 980, 620, out body);
            var top = new WrapPanel();
            var filter = new TextBox { Width = 220, Margin = new Thickness(0, 0, 8, 4), ToolTip = "Filter by song, series, track ID or mod" };
            var series = new ComboBox { Width = 180, Margin = new Thickness(0, 0, 8, 4) };
            var onlyConf = new CheckBox { Content = "Conflicts only", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 4) };
            top.Children.Add(ToolTextV1514("Filter:")); top.Children.Add(filter); top.Children.Add(series); top.Children.Add(onlyConf);
            DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var notes = ToolTextV1514("", 12, new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))); DockPanel.SetDock(notes, Dock.Bottom); body.Children.Add(notes);
            var btns = new WrapPanel();
            DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            var tracks = new List<BgmTrackV1514>();
            SoundPlayer player = null; string playingWav = "";
            Action stopPlay = () => { try { if (player != null) player.Stop(); } catch { } player = null; try { if (playingWav.Length > 0 && File.Exists(playingWav)) File.Delete(playingWav); } catch { } playingWav = ""; };
            win.Closed += (s, e) => stopPlay();
            Action refresh = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) return;
                tracks = MusicManagerV1514.Scan(root);
                if (series.Items.Count == 0) { series.Items.Add("All series"); foreach (var sname in tracks.Select(t => t.Series).Distinct().OrderBy(x => x)) series.Items.Add(sname); series.SelectedIndex = 0; }
                string f = (filter.Text ?? "").Trim();
                string ser = series.SelectedIndex > 0 ? Convert.ToString(series.SelectedItem) : "";
                foreach (var t in tracks)
                {
                    if (onlyConf.IsChecked == true && !t.InConflict) continue;
                    if (ser.Length > 0 && !string.Equals(t.Series, ser, StringComparison.OrdinalIgnoreCase)) continue;
                    if (f.Length > 0 && (t.SongName + " " + t.Series + " " + t.TrackId + " " + t.ModName + " " + t.TitleOverride).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    list.Items.Add(new ListBoxItem { Content = t.Display() + "   " + t.Series, Tag = t, Foreground = Brushes.White });
                }
                var c = MusicManagerV1514.Conflicts(tracks).Concat(MusicManagerV1514.BinaryCollisions(root)).ToList();
                notes.Text = c.Count > 0 ? string.Join("\n", c) : "No music conflicts detected.";
                status.Text = tracks.Count + " music track file(s) in enabled mods. Catalog: " + BgmCatalogV1514.All().Count + " vanilla tracks.";
            };
            Func<BgmTrackV1514> sel = () => { var li = list.SelectedItem as ListBoxItem; return li != null ? li.Tag as BgmTrackV1514 : null; };
            filter.TextChanged += (s, e) => refresh(); series.SelectionChanged += (s, e) => refresh(); onlyConf.Click += (s, e) => refresh();
            btns.Children.Add(ToolBtnV1514("Refresh", refresh));
            btns.Children.Add(ToolBtnV1514("Swap Slot…", () =>
            {
                var t = sel(); if (t == null) { status.Text = "Select a track first."; return; }
                string target = PromptSlotV1514(win, t.TrackId);
                if (string.IsNullOrEmpty(target)) return;
                target = BgmCatalogV1514.Normalize(target);
                if (!ConfirmV1514(win, "Swap track " + t.TrackId + " <-> " + target + " inside mod " + t.ModName + "?")) return;
                status.Text = MusicManagerV1514.SwapSlot(t.ModPath, t.RelInMod, t.TrackId, target); refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Edit Title…", () =>
            {
                var t = sel(); if (t == null) { status.Text = "Select a track first."; return; }
                string cur = MusicManagerV1514.ReadTitle(t.ModPath, t.TrackId) ?? t.SongName;
                string title = PromptTextV1514(win, "Song title shown in Smash for bgm_title_" + t.TrackId + " (saved only in this mod's msg_bgm+us_en.xmsbt):", cur);
                if (title == null) return;
                status.Text = MusicManagerV1514.WriteTitle(t.ModPath, t.TrackId, title); refresh();
            }));
            btns.Children.Add(ToolBtnV1514("Info", () => { var t = sel(); if (t != null) status.Text = t.TrackId + ": " + Nus3ParserV1514.ParseFile(t.FilePath).Summary() + (t.HasBank ? " (+ .nus3bank)" : ""); }));
            btns.Children.Add(ToolBtnV1514("Play", () =>
            {
                var t = sel(); if (t == null) { status.Text = "Select a track first."; return; }
                stopPlay();
                if (!VgmstreamV1514.Installed)
                {
                    if (Program.SelfTestRunV1422) { status.Text = "vgmstream-cli not installed (download offered on first Play)."; return; }
                    if (!ConfirmV1514(win, "Audio preview needs vgmstream-cli, which is not bundled. Download the official vgmstream-win64.zip from GitHub (vgmstream/vgmstream) into tools/vgmstream/?")) return;
                    status.Text = DownloadVgmstreamV1514();
                    if (!VgmstreamV1514.Installed) return;
                }
                string wav = Path.Combine(Path.GetTempPath(), "sua_preview_" + Guid.NewGuid().ToString("N") + ".wav");
                string err;
                if (VgmstreamV1514.DecodeToWav(t.FilePath, wav, out err).Length == 0) { status.Text = err; return; }
                playingWav = wav;
                player = new SoundPlayer(wav); player.Play();
                status.Text = "Playing preview of " + t.TrackId + " (1 loop, 3 s fade-out).";
            }));
            btns.Children.Add(ToolBtnV1514("Stop", () => { stopPlay(); status.Text = "Stopped."; }));
            refresh();
            return win;
        }

        string DownloadVgmstreamV1514()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string json;
                using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.UserAgent] = "SwitchModsAutoUpdater"; json = wc.DownloadString(VgmstreamV1514.ReleaseApi); }
                string url = VgmstreamV1514.FindWin64Asset(json);
                if (url.Length == 0) return "Could not find vgmstream-win64.zip in the latest vgmstream release.";
                string dir = VgmstreamV1514.ToolsDir(); Directory.CreateDirectory(dir);
                string zip = Path.Combine(dir, "vgmstream-win64.zip");
                using (var wc = new WebClient()) { wc.Headers[HttpRequestHeader.UserAgent] = "SwitchModsAutoUpdater"; wc.DownloadFile(url, zip); }
                using (var z = System.IO.Compression.ZipFile.OpenRead(zip))
                    foreach (var e in z.Entries)
                    {
                        if (e.FullName.EndsWith("/") || e.FullName.Contains("..")) continue;
                        string dst = Path.Combine(dir, e.FullName.Replace('/', '\\'));
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        e.ExtractToFile(dst, true);
                    }
                File.Delete(zip);
                return VgmstreamV1514.Installed ? "vgmstream-cli installed in tools/vgmstream/." : "vgmstream-cli.exe was not found in the downloaded archive.";
            }
            catch (Exception ex) { return "vgmstream download failed: " + ex.Message; }
        }

        internal string PromptTextV1514(Window owner, string msg, string initial)
        {
            if (TextPromptOverrideForTestV1514 != null) return TextPromptOverrideForTestV1514;
            var w = new Window { Title = "Edit", Width = 460, Height = 180, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22)) };
            var sp = new StackPanel { Margin = new Thickness(14) };
            sp.Children.Add(ToolTextV1514(msg));
            var tb = new TextBox { Text = initial ?? "" }; sp.Children.Add(tb);
            string result = null;
            var ok = MakeButton("OK", true, (s, e) => { result = tb.Text; w.DialogResult = true; });
            ok.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(ok);
            w.Content = sp; w.ShowDialog();
            return result;
        }
        public static string TextPromptOverrideForTestV1514;

        // ---------- 8. Sysmodules ----------
        public Window BuildSysmoduleDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Sysmodule RAM Budget & boot2.flag", 760, 560, out body);
            var bar = new ProgressBar { Height = 18, Minimum = 0, Maximum = SysmoduleManagerV1514.SafeCeilingMb * 1.5, Margin = new Thickness(0, 4, 0, 4) };
            var head = ToolTextV1514("");
            var hp = new StackPanel(); hp.Children.Add(head); hp.Children.Add(bar);
            DockPanel.SetDock(hp, Dock.Top); body.Children.Add(hp);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var panel = new StackPanel(); body.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            string root = ToolRootOrWarnV1514(status);
            Action rebuild = null;
            rebuild = () =>
            {
                panel.Children.Clear();
                if (root.Length == 0) return;
                var mods = SysmoduleManagerV1514.List(root);
                double used = SysmoduleManagerV1514.UsedMb(mods);
                bar.Value = Math.Min(bar.Maximum, used);
                bar.Foreground = used > SysmoduleManagerV1514.SafeCeilingMb ? Brushes.OrangeRed : new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                head.Text = "Estimated sysmodule RAM in use: " + used.ToString("0.0") + " MB of ~" + SysmoduleManagerV1514.SafeCeilingMb.ToString("0") + " MB safe budget" + (used > SysmoduleManagerV1514.SafeCeilingMb ? "  — WARNING: too many background modules may cause boot or Smash crashes." : "");
                foreach (var m in mods)
                {
                    var mm = m;
                    var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var tg = ToolBtnV1514(mm.Enabled ? "Disable" : "Enable", () =>
                    {
                        if (!mm.Enabled)
                        {
                            string warn = SysmoduleManagerV1514.BudgetWarning(SysmoduleManagerV1514.List(root), mm);
                            if (warn.Length > 0 && !ConfirmV1514(win, warn)) return;
                        }
                        if (!ConfirmV1514(win, (mm.Enabled ? "Disable " : "Enable ") + mm.Name + " (" + mm.Tid + ")?")) return;
                        status.Text = SysmoduleManagerV1514.SetEnabled(root, mm.Tid, !mm.Enabled);
                        rebuild();
                    });
                    DockPanel.SetDock(tg, Dock.Right); row.Children.Add(tg);
                    row.Children.Add(ToolTextV1514((mm.Enabled ? "● " : "○ ") + mm.Name + "  [" + mm.Tid + "]  ~" + mm.EstRamMb.ToString("0.0") + " MB  " + (mm.Enabled ? "enabled" : "disabled") + (mm.Detail.Length > 0 ? "  " + mm.Detail : ""), 12.5, mm.Enabled ? Brushes.White : Brushes.Gray));
                    panel.Children.Add(row);
                }
                if (mods.Count == 0) panel.Children.Add(ToolTextV1514("No sysmodules found in atmosphere/contents."));
            };
            rebuild();
            return win;
        }

        // ---------- 9. Hekate editor ----------
        public Window BuildHekateDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Hekate Boot Menu Editor", 720, 560, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var cfg = new WrapPanel();
            var autoboot = new ComboBox { Width = 220, Margin = new Thickness(4, 0, 12, 4) };
            var bootwait = new TextBox { Width = 50, Margin = new Thickness(4, 0, 12, 4) };
            cfg.Children.Add(ToolTextV1514("Default (autoboot):")); cfg.Children.Add(autoboot);
            cfg.Children.Add(ToolTextV1514("bootwait (s):")); cfg.Children.Add(bootwait);
            DockPanel.SetDock(cfg, Dock.Top); body.Children.Add(cfg);
            var btns = new WrapPanel(); DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            HekateIniV1514 ini = root.Length > 0 ? HekateEditorV1514.Load(root) : new HekateIniV1514();
            Action fill = null;
            fill = () =>
            {
                int keep = list.SelectedIndex;
                list.Items.Clear(); autoboot.Items.Clear(); autoboot.Items.Add("0 — show boot menu");
                var boots = ini.BootEntries;
                for (int i = 0; i < boots.Count; i++) { list.Items.Add((i + 1) + ". " + boots[i].Label + "   [" + boots[i].Header + "]"); autoboot.Items.Add((i + 1) + " — " + boots[i].Label); }
                autoboot.SelectedIndex = Math.Max(0, Math.Min(boots.Count, ini.Autoboot));
                bootwait.Text = ini.Bootwait.ToString();
                if (keep >= 0 && keep < list.Items.Count) list.SelectedIndex = keep;
            };
            btns.Children.Add(ToolBtnV1514("Move Up", () => { if (list.SelectedIndex >= 0) { int i = list.SelectedIndex; ini.MoveEntry(i, -1); fill(); list.SelectedIndex = Math.Max(0, i - 1); } }));
            btns.Children.Add(ToolBtnV1514("Move Down", () => { if (list.SelectedIndex >= 0) { int i = list.SelectedIndex; ini.MoveEntry(i, 1); fill(); list.SelectedIndex = Math.Min(list.Items.Count - 1, i + 1); } }));
            btns.Children.Add(ToolBtnV1514("Rename…", () =>
            {
                int i = list.SelectedIndex; if (i < 0) return;
                string n = PromptTextV1514(win, "New label for this boot entry:", ini.BootEntries[i].Label);
                if (string.IsNullOrEmpty(n)) return;
                ini.RenameEntry(i, n); fill();
            }));
            btns.Children.Add(ToolBtnV1514("Save (backs up .bak)", () =>
            {
                if (root.Length == 0) return;
                if (!ConfirmV1514(win, "Save changes to bootloader/hekate_ipl.ini? The current file is backed up as hekate_ipl.ini.bak.")) return;
                ini.Autoboot = Math.Max(0, autoboot.SelectedIndex);
                int bw; if (int.TryParse(bootwait.Text.Trim(), out bw)) ini.Bootwait = bw;
                status.Text = HekateEditorV1514.Save(root, ini);
            }));
            fill();
            if (root.Length > 0 && !File.Exists(HekateEditorV1514.IniPath(root))) status.Text = "bootloader/hekate_ipl.ini not found.";
            return win;
        }

        // ---------- 10. Wi-Fi Safe Mode ----------
        public Window BuildWifiSafeDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Wi-Fi Safe Mode", 680, 480, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var toggle = ToolBtnV1514("", () => { }); DockPanel.SetDock(toggle, Dock.Bottom); body.Children.Add(toggle);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            Action fill = null;
            fill = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) return;
                bool active = WifiSafeModeV1514.IsActive(root);
                if (active)
                {
                    list.Items.Add("Wi-Fi Safe Mode is ON. The previous loadout snapshot is saved.");
                    toggle.Content = "Restore Previous Loadout";
                }
                else
                {
                    var items = WifiSafeModeV1514.FindUnsafe(root);
                    list.Items.Add(items.Count + " gameplay-altering / non-Wi-Fi-safe item(s) would be disabled:");
                    foreach (var it in items) list.Items.Add("  • " + it.Name + " — " + it.Reason);
                    toggle.Content = "Turn On Wi-Fi Safe Mode";
                }
            };
            toggle.Click += (s, e) =>
            {
                if (root.Length == 0) return;
                bool active = WifiSafeModeV1514.IsActive(root);
                if (!ConfirmV1514(win, active ? "Restore the exact loadout saved before Wi-Fi Safe Mode?" : "Disable gameplay-altering mods and non-Wi-Fi-safe plugins now? Cosmetics and music stay enabled.")) return;
                status.Text = active ? WifiSafeModeV1514.Restore(root) : WifiSafeModeV1514.Enable(root);
                fill();
            };
            fill();
            return win;
        }

        // ---------- 11. Album ----------
        public Window BuildAlbumDialogV1514()
        {
            DockPanel body;
            var win = ToolShellV1514("Import Screenshots & Clips", 760, 520, out body);
            var status = ToolTextV1514(""); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status);
            var btns = new WrapPanel(); DockPanel.SetDock(btns, Dock.Bottom); body.Children.Add(btns);
            var list = ToolListV1514(); body.Children.Add(list);
            string root = ToolRootOrWarnV1514(status);
            string dest = "";
            var items = new List<AlbumItemV1514>();
            Action fill = () =>
            {
                list.Items.Clear();
                if (root.Length == 0) return;
                items = AlbumImporterV1514.Scan(root, dest);
                foreach (var g in items.GroupBy(i => i.GameName + " / " + i.Date))
                    list.Items.Add(g.Key + " — " + g.Count(i => i.Kind == "screenshot") + " screenshot(s), " + g.Count(i => i.Kind == "clip") + " clip(s), " + StorageReportV1514.Fmt(g.Sum(i => i.Size)) + (dest.Length > 0 ? ", " + g.Count(i => i.AlreadyImported) + " already imported" : ""));
                status.Text = items.Count + " album file(s) found." + (dest.Length > 0 ? " Destination: " + dest : " Choose a PC folder to import into.");
            };
            btns.Children.Add(ToolBtnV1514("Choose PC Folder…", () =>
            {
                using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose where to import screenshots and clips", ShowNewFolderButton = true })
                    if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK) { dest = fb.SelectedPath; fill(); }
            }));
            btns.Children.Add(ToolBtnV1514("Import New Files", () =>
            {
                if (dest.Length == 0) { status.Text = "Choose a PC folder first."; return; }
                status.Text = AlbumImporterV1514.Import(dest, items); fill();
            }));
            fill();
            return win;
        }
    }
}
