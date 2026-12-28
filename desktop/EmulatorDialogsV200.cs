// v2.0.0: Emulator Mode dialogs: emulator picker, kits, exefs patches, shader cache and Switch <-> Emulator sync.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    static class EmuUiV200
    {
        public static TextBlock Text(string t, double size = 13, Brush fg = null, bool bold = false)
        {
            return new TextBlock { Text = t, FontSize = size, Foreground = fg ?? ProfileUiV190.Fg, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
        }
        public static TextBox Box(string t)
        {
            return new TextBox { Text = t ?? "", Height = 26, Padding = new Thickness(5, 3, 5, 3), Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x33)), Foreground = ProfileUiV190.Fg, CaretBrush = ProfileUiV190.Fg, BorderBrush = ProfileUiV190.Edge };
        }
        public static ListBox List()
        {
            return new ListBox { Background = ProfileUiV190.Panel, Foreground = ProfileUiV190.Fg, BorderBrush = ProfileUiV190.Edge, Margin = new Thickness(0, 6, 0, 6) };
        }
        public static CheckBox Check(string t, bool on)
        {
            return new CheckBox { Content = t, IsChecked = on, Foreground = ProfileUiV190.Fg, Margin = new Thickness(0, 3, 0, 3) };
        }
        public static ComboBox Combo()
        {
            var c = new ComboBox { Height = 28, Margin = new Thickness(0, 2, 0, 6), Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x33)), Foreground = ProfileUiV190.Fg };
            ComboThemeV1424.ApplyToCombo(c);
            return c;
        }
        public static StackPanel Row(params UIElement[] items)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var i in items) r.Children.Add(i);
            return r;
        }
        public static void Top(DockPanel p, UIElement e) { DockPanel.SetDock(e, Dock.Top); p.Children.Add(e); }
        public static void Bottom(DockPanel p, UIElement e) { DockPanel.SetDock(e, Dock.Bottom); p.Children.Add(e); }
        public static string BrowseFolder(string desc, string start)
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = desc, ShowNewFolderButton = false })
            {
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) d.SelectedPath = start;
                return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null;
            }
        }
        public static bool Confirm(Window w, string msg)
        {
            if (MainWindow.ConfirmHookForTestV1514 != null) return MainWindow.ConfirmHookForTestV1514();
            if (Program.SelfTestRunV1422) return false;
            return MessageBox.Show(w, msg, w.Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        public static void OpenFolder(string dir)
        {
            try { if (Directory.Exists(dir)) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = false }); } catch { }
        }
        public static string Size(long b) { return b >= 1024L * 1024 * 1024 ? (b / 1073741824.0).ToString("0.0") + " GB" : b >= 1024 * 1024 ? (b / 1048576.0).ToString("0.0") + " MB" : (b / 1024.0).ToString("0") + " KB"; }
        public static void Frame(Window w, Window owner, string title, double width, double height)
        {
            ProfileUiV190.Frame(w, owner, title, width);
            w.Height = Math.Min(height, Math.Max(380, SystemParameters.WorkArea.Height * 0.9));
            w.MinWidth = 480; w.MinHeight = 340;
        }
    }

    public class EmulatorPickerDialogV200 : Window
    {
        public EmulatorTargetV200 Result;
        public readonly ListBox Choices;
        public readonly TextBox SdBox, ModsBox, ExeBox;
        public readonly ComboBox FamilyBox;
        public readonly TextBlock Error;
        EmulatorTargetV200 current;
        bool filling;

        public EmulatorPickerDialogV200(Window owner, List<EmulatorTargetV200> found, EmulatorTargetV200 selected)
        {
            EmuUiV200.Frame(this, owner, "Choose Emulator", 680, 600);
            var root = new DockPanel { Margin = new Thickness(16) };
            EmuUiV200.Top(root, EmuUiV200.Text("Choose Emulator", 20, null, true));
            EmuUiV200.Top(root, EmuUiV200.Text(found.Count == 0 ? "No emulator was found in the usual places. Browse to your emulator's sdcard or sdmc folder." : "Pick the emulator you want to manage, or browse to a portable emulator folder.", 13, ProfileUiV190.Muted));
            Choices = EmuUiV200.List();
            Choices.Height = 120;
            foreach (var f in found) Choices.Items.Add(f);
            Choices.SelectionChanged += (s, e) => { var t = Choices.SelectedItem as EmulatorTargetV200; if (t != null) Fill(t); };
            EmuUiV200.Top(root, Choices);
            var browse = ProfileUiV190.Btn("Browse…", false, (s, e) =>
            {
                string f = EmuUiV200.BrowseFolder("Choose your emulator's sdcard or sdmc folder", SdBox.Text);
                if (f != null) UseFolder(f);
            });
            browse.HorizontalAlignment = HorizontalAlignment.Left; browse.Margin = new Thickness(0, 0, 0, 6);
            EmuUiV200.Top(root, browse);

            var form = new StackPanel();
            SdBox = EmuUiV200.Box(""); ModsBox = EmuUiV200.Box(""); ExeBox = EmuUiV200.Box("");
            FamilyBox = EmuUiV200.Combo();
            FamilyBox.Items.Add("Yuzu / Eden / Citron / Sudachi (sdmc + load)");
            FamilyBox.Items.Add("Ryujinx (sdcard + mods/contents)");
            FamilyBox.SelectionChanged += (s, e) =>
            {
                if (filling || current == null) return;
                current.Family = FamilyBox.SelectedIndex == 1 ? "ryujinx" : "yuzu";
                ModsBox.Text = EmulatorModeV200.ModsFor(current.DataRoot, current.Family);
            };
            form.Children.Add(EmuUiV200.Text("Virtual SD card (sdcard / sdmc)", 12, ProfileUiV190.Muted));
            form.Children.Add(SdBox);
            form.Children.Add(EmuUiV200.Text("Emulator type", 12, ProfileUiV190.Muted));
            form.Children.Add(FamilyBox);
            form.Children.Add(EmuUiV200.Text("Smash mod folder (where Skyline and exefs patches live)", 12, ProfileUiV190.Muted));
            form.Children.Add(WithButton(ModsBox, "Browse…", () => { string f = EmuUiV200.BrowseFolder("Choose the emulator's Smash mod folder", ModsBox.Text); if (f != null) ModsBox.Text = f; }));
            form.Children.Add(EmuUiV200.Text("Emulator program (.exe, optional, used by Launch Emulator)", 12, ProfileUiV190.Muted));
            form.Children.Add(WithButton(ExeBox, "Browse…", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose the emulator program", Filter = "Programs (*.exe)|*.exe" };
                if (d.ShowDialog(this) == true) ExeBox.Text = d.FileName;
            }));
            Error = EmuUiV200.Text("", 12, ProfileUiV190.Bad);
            form.Children.Add(Error);
            var cancel = ProfileUiV190.Btn("Cancel", false, (s, e) => { Result = null; ProfileUiV190.Finish(this, false); });
            cancel.IsCancel = true;
            var ok = ProfileUiV190.Btn("Use This Emulator", true, (s, e) => { if (TryAccept()) ProfileUiV190.Finish(this, true); });
            ok.IsDefault = true;
            EmuUiV200.Bottom(root, EmuUiV200.Row(cancel, ok));
            root.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = root;
            if (found.Count > 0)
            {
                var pick = selected != null ? found.FirstOrDefault(f => EmulatorModeV200.Same(f.SdRoot, selected.SdRoot) && f.Name == selected.Name) : null;
                Choices.SelectedItem = pick ?? found[0];
            }
        }

        static DockPanel WithButton(TextBox box, string label, Action act)
        {
            var p = new DockPanel();
            var b = ProfileUiV190.Btn(label, false, (s, e) => act());
            b.Padding = new Thickness(10, 3, 10, 3); b.MinWidth = 70;
            DockPanel.SetDock(b, Dock.Right);
            p.Children.Add(b); p.Children.Add(box);
            return p;
        }

        public void UseFolder(string folder)
        {
            var t = EmulatorModeV200.FromFolder(folder);
            Choices.Items.Add(t);
            Choices.SelectedItem = t;
        }

        void Fill(EmulatorTargetV200 t)
        {
            filling = true;
            current = t.Clone();
            SdBox.Text = t.SdRoot; ModsBox.Text = t.ModsRoot; ExeBox.Text = t.ExePath ?? "";
            FamilyBox.SelectedIndex = t.IsRyujinx ? 1 : 0;
            Error.Text = "";
            filling = false;
        }

        public bool TryAccept()
        {
            EmulatorTargetV200 t = current != null ? current.Clone() : null;
            try
            {
                if (t == null && SdBox.Text.Trim().Length > 0) t = EmulatorModeV200.FromFolder(SdBox.Text.Trim());
                if (t != null)
                {
                    string sd = SdBox.Text.Trim();
                    if (!EmulatorModeV200.Same(sd, t.SdRoot))
                    {
                        var moved = EmulatorModeV200.FromFolder(sd);
                        t.SdRoot = moved.SdRoot; t.DataRoot = moved.DataRoot; t.Custom = true;
                    }
                    if (ModsBox.Text.Trim().Length > 0) t.ModsRoot = ModsBox.Text.Trim();
                    t.ExePath = ExeBox.Text.Trim();
                }
            }
            catch (Exception ex) { Error.Text = "That path can't be used: " + ex.Message; return false; }
            string err = EmulatorModeV200.Validate(t);
            Error.Text = err ?? "";
            if (err != null) return false;
            Result = t;
            return true;
        }
    }

    public class EmulatorKitDialogV200 : Window
    {
        public readonly List<KeyValuePair<CheckBox, StarterEssential>> Items = new List<KeyValuePair<CheckBox, StarterEssential>>();
        public readonly Button InstallButton;
        readonly TextBlock status;
        readonly EmulatorTargetV200 target;
        readonly Action<string> log;
        readonly Action done;
        readonly MainWindow main;

        public EmulatorKitDialogV200(MainWindow owner, EmulatorTargetV200 t, bool smasher, Action<string> log, Action done)
        {
            main = owner; target = t; this.log = log ?? (s => { }); this.done = done;
            string title = smasher ? EmulatorKitsV200.SmasherLabel : EmulatorKitsV200.StarterLabel;
            EmuUiV200.Frame(this, owner, title, 680, 560);
            var root = new DockPanel { Margin = new Thickness(16) };
            EmuUiV200.Top(root, EmuUiV200.Text(title, 20, null, true));
            EmuUiV200.Top(root, EmuUiV200.Text((smasher ? "Emulator-friendly Smash staples" : "The Smash mod framework your emulator needs") + " for " + t.Display + ". Skyline goes into " + EmulatorModeV200.SkylineExefs(t) + " and plugins go into " + t.SdRoot + ".", 13, ProfileUiV190.Muted));
            var list = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            var defs = EmulatorKitsV200.Detect(new SdPushTarget(t.SdRoot), smasher);
            bool opt = false;
            list.Children.Add(EmuUiV200.Text("Recommended", 14, ProfileUiV190.Accent, true));
            foreach (var e in defs)
            {
                if (!e.Core && !opt) { opt = true; var h = EmuUiV200.Text("Optional", 14, ProfileUiV190.Accent, true); h.Margin = new Thickness(0, 10, 0, 2); list.Children.Add(h); }
                string label = EmulatorKitsV200.Label(e) + (e.Installed ? "  — already installed" : "");
                if (string.IsNullOrEmpty(e.Repo))
                {
                    var row = new DockPanel { Margin = new Thickness(0, 4, 0, 2) };
                    string url = e.PageUrlV200;
                    var open = ProfileUiV190.Btn("Open Page", false, (s, a) => BrowserLinks.Open(url));
                    open.Padding = new Thickness(10, 2, 10, 2); open.MinWidth = 80;
                    DockPanel.SetDock(open, Dock.Right);
                    row.Children.Add(open);
                    var st = new StackPanel();
                    st.Children.Add(EmuUiV200.Text(label, 13, null, true));
                    st.Children.Add(EmuUiV200.Text(e.ManualNote, 12, ProfileUiV190.Muted));
                    row.Children.Add(st);
                    list.Children.Add(row);
                    continue;
                }
                var cb = EmuUiV200.Check(label, e.PreChecked);
                list.Children.Add(cb);
                Items.Add(new KeyValuePair<CheckBox, StarterEssential>(cb, e));
            }
            InstallButton = ProfileUiV190.Btn("Install Selected", true, (s, e) => Install());
            var close = ProfileUiV190.Btn("Close", false, (s, e) => Close());
            EmuUiV200.Bottom(root, EmuUiV200.Row(close, InstallButton));
            status = EmuUiV200.Text("", 12, ProfileUiV190.Muted);
            EmuUiV200.Bottom(root, status);
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = root;
        }

        void Install()
        {
            var sel = Items.Where(i => i.Key.IsChecked == true).Select(i => i.Value).ToList();
            if (sel.Count == 0) { status.Text = "Tick at least one item."; return; }
            if (!EmuUiV200.Confirm(this, "Install " + string.Join(", ", sel.Select(EmulatorKitsV200.Label).ToArray()) + " into " + target.Display + "?")) return;
            if (main != null && !main.TryBeginWriteV1737("Installing emulator kit")) { status.Text = "Nothing was installed."; return; }
            InstallButton.IsEnabled = false;
            status.Text = "Installing…";
            var th = new Thread(() =>
            {
                StarterInstallResult res;
                try { res = EmulatorKitsV200.Install(new SdPushTarget(target.SdRoot), sel, m => Dispatcher.BeginInvoke(new Action(() => { status.Text = m; log(m); })), null); }
                catch (Exception ex) { res = new StarterInstallResult { Message = "Install failed: " + ex.Message }; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (main != null) main.EndExternalWriteV1435();
                    InstallButton.IsEnabled = true;
                    status.Text = res.Message + (res.Failed.Count > 0 ? "\n" + string.Join("\n", res.Failed.ToArray()) : "");
                    status.Foreground = res.Ok ? ProfileUiV190.Good : ProfileUiV190.Warn;
                    if (done != null) done();
                }));
            });
            th.IsBackground = true; th.Start();
        }
    }

    public class ExefsPatchesDialogV200 : Window
    {
        public readonly ListBox Patches;
        readonly TextBlock status;
        readonly EmulatorTargetV200 target;
        readonly Action changed;
        readonly MainWindow main;

        public ExefsPatchesDialogV200(MainWindow owner, EmulatorTargetV200 t, Action changed)
        {
            main = owner; target = t; this.changed = changed;
            EmuUiV200.Frame(this, owner, "exefs Patches", 700, 480);
            var root = new DockPanel { Margin = new Thickness(16) };
            EmuUiV200.Top(root, EmuUiV200.Text("exefs Patches", 20, null, true));
            EmuUiV200.Top(root, EmuUiV200.Text("Patches in " + t.ModsRoot + ". Turning a patch off moves it to " + EmulatorToolsV200.DisabledPatchesDir(t) + " so the emulator skips it.", 13, ProfileUiV190.Muted));
            var close = ProfileUiV190.Btn("Close", false, (s, e) => Close());
            var open = ProfileUiV190.Btn("Open Folder", false, (s, e) => { Directory.CreateDirectory(target.ModsRoot); EmuUiV200.OpenFolder(target.ModsRoot); });
            var toggle = ProfileUiV190.Btn("Turn On / Off", true, (s, e) => ToggleSelected());
            EmuUiV200.Bottom(root, EmuUiV200.Row(open, close, toggle));
            status = EmuUiV200.Text("", 12, ProfileUiV190.Muted);
            EmuUiV200.Bottom(root, status);
            Patches = EmuUiV200.List();
            Patches.MouseDoubleClick += (s, e) => ToggleSelected();
            root.Children.Add(Patches);
            Content = root;
            Refresh(null);
        }

        void Refresh(string select)
        {
            Patches.Items.Clear();
            foreach (var p in EmulatorToolsV200.ListPatches(target))
            {
                Patches.Items.Add(p);
                if (select != null && p.Name == select) Patches.SelectedItem = p;
            }
            if (Patches.Items.Count == 0) status.Text = "No exefs patches found. Put a patch in its own folder (with an exefs subfolder) inside the Smash mod folder.";
        }

        public void ToggleSelected()
        {
            var p = Patches.SelectedItem as ExefsPatchV200;
            if (p == null) { status.Text = "Pick a patch first."; return; }
            if (p.IsSkyline && p.Enabled && !EmuUiV200.Confirm(this, "Turning off Skyline stops every Smash plugin from loading. Turn it off anyway?")) return;
            if (main != null && !main.TryBeginWriteV1737("Toggling " + p.Name)) return;
            try
            {
                string err = EmulatorToolsV200.SetPatchEnabled(target, p.Name, !p.Enabled);
                status.Text = err.Length == 0 ? p.Name + " is now " + (p.Enabled ? "off." : "on.") : err;
            }
            catch (Exception ex) { status.Text = "Could not change " + p.Name + ": " + ex.Message; }
            finally { if (main != null) main.EndExternalWriteV1435(); }
            Refresh(p.Name);
            if (changed != null) changed();
        }
    }

    public class ShaderCacheDialogV200 : Window
    {
        readonly EmulatorTargetV200 target;
        readonly TextBlock info, status;
        readonly MainWindow main;
        public string StatusText { get { return status.Text; } }

        public ShaderCacheDialogV200(MainWindow owner, EmulatorTargetV200 t)
        {
            main = owner; target = t;
            EmuUiV200.Frame(this, owner, "Shader Cache", 640, 400);
            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(EmuUiV200.Text("Smash Shader Cache", 20, null, true));
            root.Children.Add(EmuUiV200.Text("If Smash stutters or glitches after mod changes, clearing the shader cache makes the emulator rebuild it. The first matches afterwards may stutter while it rebuilds.", 13, ProfileUiV190.Muted));
            info = EmuUiV200.Text("", 13);
            info.Margin = new Thickness(0, 10, 0, 10);
            root.Children.Add(info);
            var row = new WrapPanel();
            foreach (var b in new[] {
                ProfileUiV190.Btn("Back Up", true, (s, e) => Backup()),
                ProfileUiV190.Btn("Clear…", false, (s, e) => Clear()),
                ProfileUiV190.Btn("Restore Latest Backup…", false, (s, e) => Restore()),
                ProfileUiV190.Btn("Open Folder", false, (s, e) => EmuUiV200.OpenFolder(EmulatorToolsV200.ShaderCacheDir(target))) })
            { b.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(b); }
            root.Children.Add(row);
            status = EmuUiV200.Text("", 12, ProfileUiV190.Muted);
            root.Children.Add(status);
            root.Children.Add(EmuUiV200.Row(ProfileUiV190.Btn("Close", false, (s, e) => Close())));
            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Refresh();
        }

        void Refresh()
        {
            string dir = EmulatorToolsV200.ShaderCacheDir(target);
            long size = EmulatorToolsV200.DirSize(dir);
            var bks = EmulatorToolsV200.ShaderBackups(target);
            info.Text = "Folder: " + dir + "\nSize: " + (size > 0 ? EmuUiV200.Size(size) : "empty") + "\nBackups: " + bks.Count;
        }

        void Run(string why, Func<string> work)
        {
            if (main != null && !main.TryBeginWriteV1737(why)) return;
            try { status.Text = work(); }
            catch (Exception ex) { status.Text = why + " failed: " + ex.Message; }
            finally { if (main != null) main.EndExternalWriteV1435(); }
            Refresh();
        }

        public void Backup() { Run("Shader cache backup", () => { string b = EmulatorToolsV200.BackupShaders(target); return b.Length == 0 ? "The shader cache is empty." : "Backed up to " + b + "."; }); }

        public void Clear()
        {
            if (EmulatorToolsV200.DirSize(EmulatorToolsV200.ShaderCacheDir(target)) == 0) { status.Text = "The shader cache is already empty."; return; }
            if (!EmuUiV200.Confirm(this, "Clear the Smash shader cache for " + target.Display + "?\n\nA backup is saved first.")) return;
            Run("Shader cache clear", () => { string b = EmulatorToolsV200.BackupShaders(target); int n = EmulatorToolsV200.ClearShaders(target); return "Cleared " + n + " file(s). Backup: " + b; });
        }

        public void Restore()
        {
            var bks = EmulatorToolsV200.ShaderBackups(target);
            if (bks.Count == 0) { status.Text = "There is no shader cache backup yet."; return; }
            if (!EmuUiV200.Confirm(this, "Restore the shader cache backup " + Path.GetFileName(bks[0]) + "?")) return;
            Run("Shader cache restore", () => { EmulatorToolsV200.RestoreShaders(target, bks[0]); return "Restored " + Path.GetFileName(bks[0]) + "."; });
        }
    }

    public class EmulatorSyncDialogV200 : Window
    {
        public readonly ComboBox Direction, SdDrive;
        public readonly CheckBox Mods, Workspaces, Profiles;
        public readonly ListBox Preview;
        public readonly Button SyncButton;
        public SyncPlanV200 Plan;
        readonly TextBlock status;
        readonly EmulatorTargetV200 target;
        readonly Func<ProfileStoreV190> hardware, emulator;
        readonly Action<string> log;
        readonly Action done;
        readonly MainWindow main;
        ProfileStoreV190 destProfiles;

        public EmulatorSyncDialogV200(MainWindow owner, EmulatorTargetV200 t, List<string> drives, Func<ProfileStoreV190> hardware, Func<ProfileStoreV190> emulator, Action<string> log, Action done)
        {
            main = owner; target = t; this.hardware = hardware; this.emulator = emulator; this.log = log ?? (s => { }); this.done = done;
            EmuUiV200.Frame(this, owner, "Sync Switch ↔ Emulator", 720, 600);
            var root = new DockPanel { Margin = new Thickness(16) };
            EmuUiV200.Top(root, EmuUiV200.Text("Sync Switch ↔ Emulator", 20, null, true));
            EmuUiV200.Top(root, EmuUiV200.Text("Copies between your Switch SD card and " + t.Display + ". Nothing is deleted, and files that get replaced are backed up first.", 13, ProfileUiV190.Muted));
            var form = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            form.Children.Add(EmuUiV200.Text("Direction", 12, ProfileUiV190.Muted));
            Direction = EmuUiV200.Combo();
            Direction.Items.Add("Switch → Emulator");
            Direction.Items.Add("Emulator → Switch");
            Direction.SelectedIndex = 0;
            form.Children.Add(Direction);
            form.Children.Add(EmuUiV200.Text("Switch SD card", 12, ProfileUiV190.Muted));
            SdDrive = EmuUiV200.Combo();
            foreach (var d in drives) SdDrive.Items.Add(d);
            if (drives.Count > 0) SdDrive.SelectedIndex = 0;
            var sdRow = new DockPanel();
            var browse = ProfileUiV190.Btn("Browse…", false, (s, e) =>
            {
                string f = EmuUiV200.BrowseFolder("Choose your Switch SD card", null);
                if (f == null) return;
                if (!SdDrive.Items.Contains(f)) SdDrive.Items.Add(f);
                SdDrive.SelectedItem = f;
            });
            browse.Padding = new Thickness(10, 3, 10, 3); browse.MinWidth = 70; browse.Margin = new Thickness(8, 2, 0, 6);
            DockPanel.SetDock(browse, Dock.Right);
            sdRow.Children.Add(browse); sdRow.Children.Add(SdDrive);
            form.Children.Add(sdRow);
            Mods = EmuUiV200.Check("Cosmetic mods (ultimate/mods)", true);
            Workspaces = EmuUiV200.Check("ARCropolis workspaces", false);
            Profiles = EmuUiV200.Check("Profiles", false);
            form.Children.Add(Mods); form.Children.Add(Workspaces); form.Children.Add(Profiles);
            EmuUiV200.Top(root, form);
            Direction.SelectionChanged += (s, e) => Invalidate();
            SdDrive.SelectionChanged += (s, e) => Invalidate();
            foreach (var c in new[] { Mods, Workspaces, Profiles }) { c.Checked += (s, e) => Invalidate(); c.Unchecked += (s, e) => Invalidate(); }

            var close = ProfileUiV190.Btn("Close", false, (s, e) => Close());
            var preview = ProfileUiV190.Btn("Preview", false, (s, e) => BuildPreview());
            SyncButton = ProfileUiV190.Btn("Sync Now", true, (s, e) => Sync());
            SyncButton.IsEnabled = false;
            EmuUiV200.Bottom(root, EmuUiV200.Row(close, preview, SyncButton));
            status = EmuUiV200.Text(drives.Count == 0 ? "No Switch SD card was found. Plug it in or browse to it." : "Choose what to copy, then click Preview.", 12, ProfileUiV190.Muted);
            EmuUiV200.Bottom(root, status);
            Preview = EmuUiV200.List();
            root.Children.Add(Preview);
            Content = root;
        }

        void Invalidate() { Plan = null; if (Preview != null) Preview.Items.Clear(); if (SyncButton != null) SyncButton.IsEnabled = false; }

        public bool BuildPreview()
        {
            Invalidate();
            string sd = SdDrive.SelectedItem as string;
            string err = EmulatorToolsV200.ValidateSync(sd, target.SdRoot);
            if (err != null) { status.Text = err; return false; }
            bool toEmu = Direction.SelectedIndex == 0;
            bool m = Mods.IsChecked == true, w = Workspaces.IsChecked == true, p = Profiles.IsChecked == true;
            if (!m && !w && !p) { status.Text = "Tick at least one thing to copy."; return false; }
            try
            {
                ProfileStoreV190 from = null; destProfiles = null;
                if (p) { from = toEmu ? hardware() : emulator(); destProfiles = toEmu ? emulator() : hardware(); }
                Plan = EmulatorToolsV200.PlanSync(sd, target.SdRoot, toEmu, m, w, from, destProfiles);
            }
            catch (Exception ex) { status.Text = "Could not build the preview: " + ex.Message; Plan = null; return false; }
            foreach (var a in Plan.Added) Preview.Items.Add("+ New: " + a);
            foreach (var c in Plan.Changed) Preview.Items.Add("~ Update: " + c);
            foreach (var n in Plan.Notes) Preview.Items.Add("ℹ " + n);
            status.Text = (toEmu ? "Switch → Emulator: " : "Emulator → Switch: ") + Plan.Added.Count + " new, " + Plan.Changed.Count + " updated, " + Plan.Unchanged + " unchanged (" + Plan.Copies.Count + " file(s)).";
            SyncButton.IsEnabled = Plan.Count > 0;
            return true;
        }

        public void Sync()
        {
            if (Plan == null && !BuildPreview()) return;
            var plan = Plan;
            if (plan.Count == 0) return;
            string dir = plan.ToEmulator ? "from your Switch SD card to " + target.Display : "from " + target.Display + " to your Switch SD card";
            if (!EmuUiV200.Confirm(this, "Copy " + plan.Count + " item(s) " + dir + "?\n\nFrom: " + plan.Source + "\nTo: " + plan.Dest)) return;
            if (main != null && !main.TryBeginWriteV1737("Syncing mods")) return;
            SyncButton.IsEnabled = false;
            status.Text = "Copying…";
            var dest = destProfiles;
            string bk = Path.Combine(EmulatorModeV200.StateDir(target), "sync_backups", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Action finish = null;
            int n = 0; string error = null;
            Action work = () => { try { n = EmulatorToolsV200.RunSync(plan, dest, bk); } catch (Exception ex) { error = ex.Message; } };
            finish = () =>
            {
                if (main != null) main.EndExternalWriteV1435();
                Plan = null;
                status.Text = error == null ? "Sync finished: " + n + " file(s) copied" + (plan.Profiles.Count > 0 ? " and " + plan.Profiles.Count + " profile(s) saved." : ".") : "Sync stopped: " + error;
                status.Foreground = error == null ? ProfileUiV190.Good : ProfileUiV190.Bad;
                log(status.Text);
                if (done != null) done();
            };
            if (Program.SelfTestRunV1422) { work(); finish(); return; }
            var th = new Thread(() => { work(); Dispatcher.BeginInvoke(finish); });
            th.IsBackground = true; th.Start();
        }
    }
}
