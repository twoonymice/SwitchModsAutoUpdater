// v2.1.21 (Eric): file-level and mod-level actions inside the per-mod sound view.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class SoundViewActionsV2121
    {
        public Func<string, bool> IsModEnabled;
        public Func<string, bool, string> ToggleMod;        // (path, currentlyEnabled) -> status
        public Action<string, Action> UninstallMod;         // (path, after)
        public Func<string> FindMod;                        // current folder of this mod, "" when gone
        public Action<string, Action> Guard;                // write guard
        public Func<string, bool> Confirm;
        public Action Changed;                              // files of this mod changed
    }

    public sealed partial class SoundSubmenuV2120
    {
        public static Action<string> OpenLocationHookForTestV2121;
        public SoundViewActionsV2121 ActionsV2121;
        public Button ModToggleButtonV2121, ModUninstallButtonV2121;
        public Button OpenFileButtonV2121, ToggleFileButtonV2121, DeleteFileButtonV2121;
        DockPanel headV2121;
        WrapPanel fileBarV2121;
        TextBlock fileLabelV2121;
        ContextMenu fileMenuV2121;
        MenuItem miToggleV2121;
        bool relandingV2121, modEnabledV2121;
        string landFileV2121 = "", landMsgV2121 = "";
        int landIndexV2121;
        readonly Dictionary<SoundEntryV2120, Button> cardPlayV2121 = new Dictionary<SoundEntryV2120, Button>();
        Button cardPlayingV2121;

        public Button CardPlayButtonForTestV2121(SoundEntryV2120 e) { Button b; return cardPlayV2121.TryGetValue(e, out b) ? b : null; }

        static Button ActionBtn(string text, string tag, string kind, Action a)
        {
            var b = ToolRevampV216.ToggleButton(text, tag);
            MainListButtonStyleV2118.Apply(b, kind);
            MainListButtonStyleV2118.ApplyMenuSize(b);
            b.VerticalAlignment = VerticalAlignment.Center;
            ToolTipService.SetShowOnDisabled(b, true);
            b.Click += delegate { a(); };
            return b;
        }

        void BuildFileBarV2121()
        {
            fileBarV2121 = new WrapPanel { Margin = new Thickness(0, 2, 0, 4), Tag = "SoundFileBarV2121", Visibility = Visibility.Collapsed };
            OpenFileButtonV2121 = ActionBtn("Open File Location", "SoundFileOpenV2121", "default", () => OpenFileV2121(SelectedGroupV2121()));
            OpenFileButtonV2121.ToolTip = "Show the selected sound's file in File Explorer.";
            ToggleFileButtonV2121 = ActionBtn("Disable File", "SoundFileToggleV2121", "toggle-disable", () => ToggleFileV2121(SelectedGroupV2121()));
            DeleteFileButtonV2121 = ActionBtn("Delete File", "SoundFileDeleteV2121", "uninstall", () => DeleteFileV2121(SelectedGroupV2121()));
            fileLabelV2121 = new TextBlock { Foreground = ToolRevampV216.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 4), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 520 };
            fileBarV2121.Children.Add(OpenFileButtonV2121);
            fileBarV2121.Children.Add(ToggleFileButtonV2121);
            fileBarV2121.Children.Add(DeleteFileButtonV2121);
            fileBarV2121.Children.Add(fileLabelV2121);
            DockPanel.SetDock(fileBarV2121, Dock.Top);
            Root.Children.Add(fileBarV2121);
        }

        public void EnableActionsV2121(SoundViewActionsV2121 a)
        {
            ActionsV2121 = a;
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            ModToggleButtonV2121 = ActionBtn("Disable Mod", "SoundModToggleV2121", "toggle-disable", ToggleModV2121);
            ModUninstallButtonV2121 = ActionBtn("Uninstall Mod", "SoundModUninstallV2121", "uninstall", UninstallModV2121);
            ModUninstallButtonV2121.ToolTip = "Uninstall the whole mod (asks for confirmation).";
            p.Children.Add(ModToggleButtonV2121); p.Children.Add(ModUninstallButtonV2121);
            DockPanel.SetDock(p, Dock.Right);
            headV2121.Children.Insert(headV2121.Children.Count - 1, p);
            fileBarV2121.Visibility = Visibility.Visible;
            AddEditButtonsV221();   // v2.2.1: Replace..., Add sound..., Restore original sounds
            UpdateModButtonsV2121();
            UpdateFileBarV2121();
        }

        public void FrameArtLikeMainListV2121()
        {
            var bmp = art.Source as BitmapSource;
            if (bmp != null) SoundsThumbV2120.FrameLikeMainList(art, bmp, 46);
        }

        SoundFileGroupV2120 GroupOf(SoundEntryV2120 e)
        {
            return e == null ? null : Groups.FirstOrDefault(g => string.Equals(g.FilePath, e.FilePath, StringComparison.OrdinalIgnoreCase));
        }
        public SoundFileGroupV2120 SelectedGroupV2121() { return GroupOf(Selected) ?? (Groups.Count == 1 ? Groups[0] : null); }

        static string ScopeTip(SoundFileGroupV2120 g)
        {
            int n = g.Entries.Count;
            return n > 1 ? " Applies to all " + n + " sounds packed in " + SoundFileActionsV2121.BaseName(g.FilePath) + "." : "";
        }

        string ToggleTip(SoundFileGroupV2120 g)
        {
            string why = SoundFileActionsV2121.CannotToggleReason(ModPath, g.FilePath);
            if (why.Length > 0) return why;
            return (SoundFileActionsV2121.IsDisabled(g.FilePath)
                ? "Turn this file back on in game."
                : "Turn only this file off in game (adds a leading dot to its name, which ARCropolis skips). You can turn it back on any time.") + ScopeTip(g);
        }

        void UpdateFileBarV2121()
        {
            if (fileBarV2121 == null || ActionsV2121 == null) return;
            var g = SelectedGroupV2121();
            OpenFileButtonV2121.IsEnabled = DeleteFileButtonV2121.IsEnabled = g != null && !relandingV2121;
            if (g == null) { ToggleFileButtonV2121.IsEnabled = false; fileLabelV2121.Text = Groups.Count == 0 ? "" : "Select a sound for file actions"; return; }
            bool off = SoundFileActionsV2121.IsDisabled(g.FilePath);
            ToggleFileButtonV2121.Content = off ? "Enable File" : "Disable File";
            MainListButtonStyleV2118.Apply(ToggleFileButtonV2121, off ? "toggle-enable" : "toggle-disable");
            ToggleFileButtonV2121.IsEnabled = !relandingV2121 && SoundFileActionsV2121.CannotToggleReason(ModPath, g.FilePath).Length == 0;
            ToggleFileButtonV2121.ToolTip = ToggleTip(g);
            DeleteFileButtonV2121.ToolTip = "Permanently delete this file (asks for confirmation)." + ScopeTip(g);
            fileLabelV2121.Text = SoundFileActionsV2121.BaseName(g.FilePath) + (off ? " (disabled)" : "") + (g.Entries.Count > 1 ? "  - whole file, " + g.Entries.Count + " entries" : "");
            fileLabelV2121.ToolTip = g.FilePath;
        }

        UIElement GroupHeaderV2121(SoundFileGroupV2120 g, TextBlock title)
        {
            bool off = SoundFileActionsV2121.IsDisabled(g.FilePath);
            if (off) title.Foreground = ToolRevampV216.Muted;
            if (ActionsV2121 == null) return title;
            var dp = new DockPanel { Margin = new Thickness(4, 8, 4, 4) };
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            var acts = new List<Button> { ActionBtn("Open Location", "SoundGroupOpenV2121", "default", () => OpenFileV2121(g)) };
            if (SoundFileActionsV2121.CannotToggleReason(ModPath, g.FilePath).Length == 0)
            {
                var t = ActionBtn(off ? "Enable File" : "Disable File", "SoundGroupToggleV2121", off ? "toggle-enable" : "toggle-disable", () => ToggleFileV2121(g));
                t.ToolTip = ToggleTip(g);
                acts.Add(t);
            }
            acts.Add(ActionBtn("Delete", "SoundGroupDeleteV2121", "uninstall", () => DeleteFileV2121(g)));
            foreach (var b in acts) { b.Padding = new Thickness(7, 1, 7, 1); b.Margin = new Thickness(5, 0, 0, 0); b.FontSize = 11; b.Focusable = false; p.Children.Add(b); }
            DockPanel.SetDock(p, Dock.Right);
            dp.Children.Add(p);
            title.Margin = new Thickness(0); title.VerticalAlignment = VerticalAlignment.Center;
            dp.Children.Add(title);
            return dp;
        }

        MenuItem Mi(string text, Action<SoundFileGroupV2120> a)
        {
            var m = new MenuItem { Header = text };
            m.Click += delegate { a(SelectedGroupV2121()); };
            fileMenuV2121.Items.Add(m);
            return m;
        }

        void AttachFileMenuV2121(FrameworkElement el, SoundEntryV2120 e)
        {
            if (ActionsV2121 == null) return;
            if (fileMenuV2121 == null)
            {
                fileMenuV2121 = new ContextMenu();
                Mi("Open File Location", OpenFileV2121);
                miToggleV2121 = Mi("Disable File", ToggleFileV2121);
                Mi("Delete File", DeleteFileV2121);
            }
            el.ContextMenu = fileMenuV2121;
            el.ContextMenuOpening += delegate
            {
                Select(e);
                var g = SelectedGroupV2121();
                if (g == null) return;
                miToggleV2121.Header = SoundFileActionsV2121.IsDisabled(g.FilePath) ? "Enable File" : "Disable File";
                miToggleV2121.IsEnabled = SoundFileActionsV2121.CannotToggleReason(ModPath, g.FilePath).Length == 0;
                miToggleV2121.ToolTip = ToggleTip(g);
                ToolTipService.SetShowOnDisabled(miToggleV2121, true);
            };
        }

        bool NoAudibleV2121()
        {
            var all = All;
            if (!SoundMuteV2121.AllMuted(all)) return false;
            Say(SoundMuteV2121.Explain(all.Count(x => x.Silent && !x.Empty && x.Playable)), true);
            if (player != null && !player.IsPlayingV2120) player.NowPlayingText.Text = ModName + " - all sounds are muted by the mod";
            return true;
        }

        void CardPlayV2121(SoundEntryV2120 e)
        {
            if (ReferenceEquals(e, Current) && player != null && player.IsOpenForTest && !(player.IsPausedForTest))
            {
                if (!player.IsPlayingV2120) Play(e); else player.TogglePlayPause();
                return;
            }
            if (ReferenceEquals(e, Current) && player != null && player.IsOpenForTest) { player.TogglePlayPause(); return; }
            Play(e);
        }

        void SyncCardIconsV2121()
        {
            if (Closed) return;
            Button want = null;
            if (player != null && player.ShowsPlayingV2121 && Current != null) cardPlayV2121.TryGetValue(Current, out want);
            if (ReferenceEquals(want, cardPlayingV2121)) return;
            if (cardPlayingV2121 != null) cardPlayingV2121.Content = SoundPlayerIconsV2117.PlayIcon(12);
            cardPlayingV2121 = want;
            if (want != null) want.Content = SoundPlayerIconsV2117.PauseIcon(12);
        }

        public void OpenFileV2121(SoundFileGroupV2120 g)
        {
            if (g == null) { Say("Select a sound first.", true); return; }
            if (OpenLocationHookForTestV2121 != null) { OpenLocationHookForTestV2121(g.FilePath); return; }
            ToolRevampV216.OpenInExplorer(g.FilePath, status);
        }

        void HaltV2121()
        {
            generation++;
            Current = null;
            if (player != null) player.StopAndClose();
        }

        string Guarded(string why, Func<string> fn)
        {
            string err = "Nothing was changed.";
            Action run = () => { try { err = fn(); } catch (Exception ex) { err = ex.Message; } };
            if (ActionsV2121 != null && ActionsV2121.Guard != null) ActionsV2121.Guard(why, run); else run();
            return err;
        }

        public void ToggleFileV2121(SoundFileGroupV2120 g)
        {
            if (g == null || relandingV2121) return;
            bool disable = !SoundFileActionsV2121.IsDisabled(g.FilePath);
            string name = SoundFileActionsV2121.BaseName(g.FilePath), moved = "";
            int idx = Selected != null && Selected.FilePath == g.FilePath ? Selected.Index : -1;
            HaltV2121();
            string err = FtpEditV223(() => Guarded((disable ? "Disabling" : "Enabling") + " sound file", () => SoundFileActionsV2121.SetDisabled(ModPath, g, disable, out moved)));
            if (err.Length > 0) { Say(err, true); return; }
            FilesChangedV2121(moved, idx, (disable ? "Disabled " : "Enabled ") + name + (disable ? ". The game will no longer use it; you can still preview it here." : "."));
        }

        public void DeleteFileV2121(SoundFileGroupV2120 g)
        {
            if (g == null || relandingV2121 || ActionsV2121 == null || ActionsV2121.Confirm == null) return;
            string name = SoundFileActionsV2121.BaseName(g.FilePath);
            var files = SoundFileActionsV2121.FilesOf(g);
            string ask = "Permanently delete this sound file from " + ModName + "?\n\n" + g.RelPath
                + (files.Count > 1 ? "\n(with its companion " + Path.GetFileName(files[1]) + ")" : "")
                + "\n" + g.Entries.Count + " sound entr" + (g.Entries.Count == 1 ? "y" : "ies") + " will be removed. This cannot be undone."
                + (SoundFileActionsV2121.CannotToggleReason(ModPath, g.FilePath).Length == 0 ? "\n\nTo keep the file but stop the game from using it, choose No and use Disable File." : "");
            if (!ActionsV2121.Confirm(ask)) return;
            HaltV2121();
            string err = FtpEditV223(() => Guarded("Deleting sound file", () => SoundFileActionsV2121.Delete(ModPath, g)));
            if (err.Length > 0) { Say(err, true); if (!File.Exists(g.FilePath)) FilesChangedV2121("", -1, err); return; }
            FilesChangedV2121("", -1, "Deleted " + name + ".");
        }

        void FilesChangedV2121(string land, int idx, string msg)
        {
            ReloadV2121(land, idx, msg);
            if (ActionsV2121 != null && ActionsV2121.Changed != null) { try { ActionsV2121.Changed(); } catch { } }
        }

        void ReloadV2121(string land, int idx, string msg)
        {
            if (Closed) return;
            relandingV2121 = true; landFileV2121 = land ?? ""; landIndexV2121 = idx; landMsgV2121 = msg ?? "";
            UpdateFileBarV2121();
            Load(false);
        }

        void FinishReloadV2121(SoundEntryV2120 fallback)
        {
            relandingV2121 = false;
            var inFile = All.Where(e => string.Equals(e.FilePath, landFileV2121, StringComparison.OrdinalIgnoreCase)).ToList();
            Selected = inFile.FirstOrDefault(e => e.Index == landIndexV2121) ?? inFile.FirstOrDefault(e => !e.IsSkippable) ?? inFile.FirstOrDefault() ?? fallback;
            Render();
            if (landMsgV2121.Length > 0) Say(landMsgV2121, false);
        }

        void UpdateModButtonsV2121()
        {
            if (ActionsV2121 == null || ModToggleButtonV2121 == null) return;
            try { modEnabledV2121 = ActionsV2121.IsModEnabled(ModPath); } catch { modEnabledV2121 = false; }
            ModToggleButtonV2121.Content = modEnabledV2121 ? "Disable Mod" : "Enable Mod";
            MainListButtonStyleV2118.Apply(ModToggleButtonV2121, modEnabledV2121 ? "toggle-disable" : "toggle-enable");
            ModToggleButtonV2121.ToolTip = (modEnabledV2121 ? "Disable" : "Enable") + " the whole mod " + ModName + ".";
        }

        public void ToggleModV2121()
        {
            if (ActionsV2121 == null || Closed) return;
            string msg;
            try { msg = ActionsV2121.ToggleMod(ModPath, modEnabledV2121) ?? ""; }
            catch (Exception ex) { Say("Could not toggle " + ModName + ": " + ex.Message, true); return; }
            SyncModStateV2121(msg);
            if (!Closed && msg.Length > 0) Say(msg, false);
        }

        public void UninstallModV2121()
        {
            if (ActionsV2121 == null || Closed) return;
            try { ActionsV2121.UninstallMod(ModPath, () => SyncModStateV2121("")); }
            catch (Exception ex) { Say("Could not uninstall " + ModName + ": " + ex.Message, true); }
        }

        static string Rebase(string p, string from, string to)
        {
            return !string.IsNullOrEmpty(p) && p.StartsWith(from, StringComparison.OrdinalIgnoreCase) ? to + p.Substring(from.Length) : "";
        }

        // Follows the mod after a change made here or in any other view.
        public void SyncModStateV2121(string msg)
        {
            if (Closed || ActionsV2121 == null) return;
            string now = Directory.Exists(ModPath) ? ModPath : (ActionsV2121.FindMod() ?? "");
            if (now.Length == 0) { if (onClose != null) onClose(); return; }
            if (!string.Equals(now, ModPath, StringComparison.OrdinalIgnoreCase))
            {
                string from = ModPath.TrimEnd('\\', '/'), to = now.TrimEnd('\\', '/');
                string land = Selected != null ? Rebase(Selected.FilePath, from, to) : "";
                int idx = Selected != null ? Selected.Index : -1;
                HaltV2121();
                ModPath = now;
                preferFile = Rebase(preferFile, from, to);
                ReloadV2121(land, idx, msg);
            }
            UpdateModButtonsV2121();
        }
    }
}
