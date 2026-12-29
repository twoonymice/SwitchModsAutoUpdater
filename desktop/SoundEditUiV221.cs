// v2.2.1 (Eric): Sounds Manager editing buttons (Replace..., Add sound..., Restore original) and the
// "Show mods without sounds" toggle. Same code path in Normal and Emulator Mode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace SwitchAutoUpdater
{
    public static class SoundsFilterV221
    {
        public static bool ShowWithoutSounds = false;   // default off (2.1.19 hides them)
        public static CheckBox ToggleForTest;

        public static bool Include(CachedModV2123 m) { return m != null && (m.HasAudio || ShowWithoutSounds); }

        // Soundless mods that belong on this category tab, as SFX-style rows that open the mod's sound view.
        public static List<SfxEntryV217> SoundlessRows(SoundsSnapshotV2123 s, SoundCategoryV2117 category, string f)
        {
            var res = new List<SfxEntryV217>();
            if (!ShowWithoutSounds || s == null) return res;
            foreach (var m in s.Mods.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (m.HasAudio) continue;
                SoundCategoryV2117 cat = m.HasStageDir ? SoundCategoryV2117.Stages
                    : Directory.Exists(Path.Combine(m.Path, "fighter")) ? SoundCategoryV2117.Fighters
                    : Directory.Exists(Path.Combine(m.Path, "ui")) ? SoundCategoryV2117.MenusUi : SoundCategoryV2117.Other;
                if (cat != category) continue;
                if (!string.IsNullOrEmpty(f) && (m.Name ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool enabled = true;
                try { enabled = s.Workspace == null || s.Workspace.IsEnabled(m.Path); } catch { }
                res.Add(new SfxEntryV217 { ModName = m.Name, ModPath = m.Path, Category = "No sounds yet", Key = "nosound|" + m.Path, Enabled = enabled });
            }
            return res;
        }
    }

    public sealed partial class SoundSubmenuV2120
    {
        // v2.2.3: over Wi-Fi FTP the edit happens in the local mirror, then is uploaded after confirmation.
        string FtpEditV223(Func<string> edit)
        {
            if (!FtpSoundEditV223.IsMirrorPath(ModPath)) return edit();
            string lazyV224 = FtpSoundEditV223.EnsureMod(ModPath);   // v2.2.4: make sure this mod's files are real, not placeholders
            if (lazyV224.Length > 0) return lazyV224;
            var before = FtpSoundEditV223.Snapshot(ModPath);
            string err = edit();
            if (err.Length > 0) return err;
            bool cancelled;
            Func<string, bool> confirm = FtpSoundEditV223.ConfirmUploadForTest;
            if (confirm == null) confirm = q => ActionsV2121 != null && ActionsV2121.Confirm != null ? ActionsV2121.Confirm(q + "\n\nThe original file is backed up first.") : true;
            string up = FtpSoundEditV223.SyncAfterEdit(ModPath, before, confirm, out cancelled);
            return up;
        }

        public Button ReplaceSoundButtonV221, AddSoundButtonV221, RestoreSoundsButtonV221;
        public static string PickAudioForTestV221;      // tests: chosen source file
        public static string PickTargetForTestV221;     // tests: chosen add target

        internal void AddEditButtonsV221()
        {
            if (ReplaceSoundButtonV221 != null || fileBarV2121 == null) return;
            ReplaceSoundButtonV221 = ActionBtn("Replace...", "SoundReplaceV221", "default", ReplaceSoundV221);
            ReplaceSoundButtonV221.ToolTip = "Replace the selected sound with your own audio file (WAV, MP3, OGG or FLAC). The original is backed up first.";
            AddSoundButtonV221 = ActionBtn("Add sound...", "SoundAddV221", "default", AddSoundV221);
            AddSoundButtonV221.ToolTip = "Add your own sound to this mod at the correct ARCropolis path.";
            RestoreSoundsButtonV221 = ActionBtn("Restore original sounds", "SoundRestoreV221", "default", RestoreSoundsV221);
            RestoreSoundsButtonV221.ToolTip = "Undo sound edits made in the app and bring back the mod author's files.";
            int at = Math.Max(0, fileBarV2121.Children.IndexOf(fileLabelV2121));
            fileBarV2121.Children.Insert(at, ReplaceSoundButtonV221);
            fileBarV2121.Children.Insert(at + 1, AddSoundButtonV221);
            fileBarV2121.Children.Insert(at + 2, RestoreSoundsButtonV221);
        }

        string PickWavV221(string title)
        {
            if (PickAudioForTestV221 != null) return PickAudioForTestV221;
            var d = new OpenFileDialog { Title = title, Filter = "Audio (*.wav;*.mp3;*.ogg;*.flac)|*.wav;*.mp3;*.ogg;*.flac|All files (*.*)|*.*" };
            return d.ShowDialog() == true ? d.FileName : "";
        }

        bool AskV221(string q)
        {
            if (ActionsV2121 != null && ActionsV2121.Confirm != null) return ActionsV2121.Confirm(q);
            return MessageBox.Show(q, "Sounds", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }

        public void ReplaceSoundV221()
        {
            var e = Selected;
            var g = SelectedGroupV2121();
            if (g == null) { Say("Select a sound first.", true); return; }
            string src = PickWavV221("Choose an audio file to replace " + (e != null ? e.Name : g.FileName));
            if (string.IsNullOrEmpty(src)) return;
            int idx = e != null && string.Equals(e.FilePath, g.FilePath, StringComparison.OrdinalIgnoreCase) ? e.Index : (g.Entries.Count > 0 ? g.Entries[0].Index : 1);
            string what = e != null ? e.Name : g.FileName;
            if (!AskV221("Replace \"" + what + "\" in " + ModName + " with " + Path.GetFileName(src) + "?\n\nThe original file is backed up first, and Restore original sounds can undo this.")) return;
            HaltV2121();
            string target = g.FilePath;
            string err = FtpEditV223(() => Guarded("Replacing sound", () => SoundEditV221.Replace(ModPath, target, idx, src)));
            if (err.Length > 0) { Say(err, true); return; }
            FilesChangedV2121(target, idx, "Replaced " + what + " with " + Path.GetFileName(src) + ".");
        }

        public void AddSoundV221()
        {
            if (string.IsNullOrEmpty(ModPath) || !Directory.Exists(ModPath)) { Say("This mod's folder was not found.", true); return; }
            var targets = SoundEditV221.SuggestTargets(ModPath);
            string rel = PickTargetForTestV221;
            if (rel == null)
            {
                var w = new Window { Title = "Add sound to " + ModName, Width = 560, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x24)) };
                try { w.Owner = Window.GetWindow(Root); } catch { }
                var sp = new StackPanel { Margin = new Thickness(14) };
                sp.Children.Add(new TextBlock { Text = "Where should the new sound go? (ARCropolis path inside the mod)", Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) });
                var cb = new ComboBox { IsEditable = true, ItemsSource = targets, SelectedIndex = 0 };
                sp.Children.Add(cb);
                var ok = new Button { Content = "Next: choose audio...", Width = 170, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true };
                ok.Click += delegate { w.DialogResult = true; };
                sp.Children.Add(ok);
                w.Content = sp;
                if (w.ShowDialog() != true) return;
                rel = (cb.Text ?? "").Trim();
            }
            if (string.IsNullOrEmpty(rel) || rel.Contains("..") || Path.IsPathRooted(rel)) { Say("Choose a path inside the mod.", true); return; }
            if (!Path.HasExtension(rel)) rel += ".nus3audio";
            string src = PickWavV221("Choose an audio file to add");
            if (string.IsNullOrEmpty(src)) return;
            if (!AskV221("Add " + Path.GetFileName(src) + " to " + ModName + " as\n" + rel + "?")) return;
            string relF = rel;
            string err = FtpEditV223(() => Guarded("Adding sound", () => SoundEditV221.Add(ModPath, relF, src)));
            if (err.Length > 0) { Say(err, true); return; }
            FilesChangedV2121(Path.Combine(ModPath, rel.Replace('/', Path.DirectorySeparatorChar)), -1, "Added " + rel + ".");
        }

        public void RestoreSoundsV221()
        {
            if (!SoundEditV221.HasBackup(ModPath)) { Say("No sound edits to restore for this mod.", true); return; }
            if (!AskV221("Restore the original sounds of " + ModName + "?\n\nSound edits made in the app (replaced, added or deleted sounds) will be undone.")) return;
            HaltV2121();
            string err = FtpEditV223(() => Guarded("Restoring original sounds", () => SoundEditV221.RestoreOriginal(ModPath)));
            if (err.Length > 0) { Say(err, true); return; }
            FilesChangedV2121("", -1, "Restored the original sounds of " + ModName + ".");
        }
    }
}
