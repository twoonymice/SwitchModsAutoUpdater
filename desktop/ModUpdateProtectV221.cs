// v2.2.1 (Eric): protect changes made in the app when a mod is updated.
// Before a mod update replaces a mod that has recorded changes, one review dialog lists them.
// By default the update restores the author's slots and sounds; the user can keep slot or sound changes,
// or skip the mod. Nothing is written until the user confirms.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class ModUpdateChoiceV221
    {
        public string Mod = "";
        public bool Skip, KeepSlots, KeepSounds;
    }

    public sealed class ModChangeReviewV221
    {
        public string Mod = "", Summary = "";
        public bool HasSlots, HasSounds;
        public string SlotBlocked = "", SoundBlocked = "";   // non-empty = cannot keep, with reason
    }

    public static class ModUpdateProtectV221
    {
        // Tests / automation: decide without showing the dialog. Null = show the dialog.
        public static Func<List<ModChangeReviewV221>, List<ModUpdateChoiceV221>> ReviewHookForTest;
        public static List<ModChangeReviewV221> LastReviewForTest;

        static bool IsSoundKind(string k) { return k.StartsWith("sound-", StringComparison.Ordinal); }

        public static List<ModChangeReviewV221> BuildReview(IEnumerable<string> mods, string updatedSourceDir, string updatedMod)
        {
            return BuildReview(mods, updatedSourceDir, updatedMod, null);
        }

        public static List<ModChangeReviewV221> BuildReview(IEnumerable<string> mods, string updatedSourceDir, string updatedMod, IPushTarget target)
        {
            var res = new List<ModChangeReviewV221>();
            foreach (string mod in mods.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var ch = SoundChangeManifestV221.For(mod);
                if (ch.Count == 0) continue;
                var r = new ModChangeReviewV221 { Mod = mod, Summary = SoundChangeManifestV221.Summary(mod) };
                r.HasSlots = ch.Any(x => x[1] == "slot");
                r.HasSounds = ch.Any(x => IsSoundKind(x[1]));
                bool same = updatedMod != null && string.Equals(updatedMod, mod, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(updatedSourceDir) && Directory.Exists(updatedSourceDir);
                if (same && r.HasSounds)
                {
                    foreach (var c in ch.Where(x => x[1] == "sound-replaced" || x[1] == "sound-disabled" || x[1] == "sound-deleted"))
                    {
                        string rel = c[2].Split('#')[0];
                        string p = Path.Combine(updatedSourceDir, rel.Replace('/', Path.DirectorySeparatorChar));
                        string dis = Path.Combine(Path.GetDirectoryName(p), "." + Path.GetFileName(p));
                        if (!File.Exists(p) && !File.Exists(dis)) { r.SoundBlocked = "The updated mod no longer has " + rel + "."; break; }
                    }
                    if (r.SoundBlocked.Length == 0 && ch.Where(x => x[1] == "sound-replaced" || x[1] == "sound-added").Any(x => !File.Exists(SoundEditV221.UserCopy(mod, x[2].Split('#')[0]))))
                        r.SoundBlocked = "The saved copy of your edited sounds is missing.";
                }
                if (same && r.HasSlots)
                {
                    foreach (var c in ch.Where(x => x[1] == "slot"))
                    {
                        string fighter, from, to;
                        if (!ParseSlot(c[2], out fighter, out from, out to)) continue;
                        string body = Path.Combine(updatedSourceDir, "fighter", fighter);
                        if (!Directory.Exists(body)) { r.SlotBlocked = "The updated mod no longer has " + fighter + " files."; break; }
                        if (!SlotPresent(updatedSourceDir, fighter, from) && !SlotPresent(updatedSourceDir, fighter, to)) { r.SlotBlocked = "The updated mod no longer uses slot " + from + " for " + fighter + "."; break; }
                    }
                }
                if (target != null && r.HasSlots && r.SlotBlocked.Length == 0 && same)
                {
                    string clash = SlotConflict(target, mod, updatedSourceDir, ch.Where(x => x[1] == "slot").ToList());
                    if (clash.Length > 0) r.SlotBlocked = clash;
                }
                res.Add(r);
            }
            return res;
        }

        static bool SlotPresent(string modDir, string fighter, string slot)
        {
            try
            {
                string f = Path.Combine(modDir, "fighter", fighter);
                if (!Directory.Exists(f)) return false;
                return Directory.GetDirectories(f, slot, SearchOption.AllDirectories).Length > 0
                    || Directory.GetFiles(f, "*" + slot + "*", SearchOption.AllDirectories).Length > 0;
            }
            catch { return false; }
        }

        // v2.2.2: other enabled mods whose files the updated mod would share after re-targeting the slot.
        public static string SlotConflict(IPushTarget target, string modFolder, string updatedSourceDir, List<string[]> slotChanges)
        {
            try
            {
                if (target == null || string.IsNullOrEmpty(updatedSourceDir) || !Directory.Exists(updatedSourceDir)) return "";
                var mine = ModConflictDetector.ScanLocalDirectory(updatedSourceDir, System.Threading.CancellationToken.None);
                var remapped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string f in mine)
                {
                    string g = f;
                    foreach (var c in slotChanges)
                    {
                        string fighter, from, to;
                        if (!ParseSlot(c[2], out fighter, out from, out to)) continue;
                        g = SwapSlotToken(g, from, to);
                    }
                    remapped.Add(g);
                }
                if (remapped.Count == 0) return "";
                var clash = new List<string>();
                foreach (var e in target.List("ultimate/mods") ?? new List<FsEntry>())
                {
                    if (!e.IsDir || e.Name == "." || e.Name == ".." || string.Equals(e.Name, modFolder, StringComparison.OrdinalIgnoreCase)) continue;
                    var other = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    CollectRemote(target, "ultimate/mods/" + e.Name, "", other, 0);
                    if (remapped.Overlaps(other)) clash.Add(e.Name);
                }
                return clash.Count == 0 ? "" : "Conflicts with " + string.Join(", ", clash.ToArray()) + " after moving the slot.";
            }
            catch { return ""; }
        }

        static string SwapSlotToken(string rel, string from, string to)
        {
            var parts = rel.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(parts[i], from, StringComparison.OrdinalIgnoreCase)) { parts[i] = to; continue; }
                parts[i] = System.Text.RegularExpressions.Regex.Replace(parts[i], "_" + from + "(?=[_.]|$)", "_" + to, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            return string.Join("/", parts);
        }

        static void CollectRemote(IPushTarget target, string rel, string sub, HashSet<string> outp, int depth)
        {
            if (depth > 24) return;
            foreach (var e in target.List(rel) ?? new List<FsEntry>())
            {
                if (e.Name == "." || e.Name == "..") continue;
                string s = sub.Length == 0 ? e.Name : sub + "/" + e.Name;
                if (e.IsDir) CollectRemote(target, rel + "/" + e.Name, s, outp, depth + 1);
                else if (!ModConflictDetector.IsIgnoredMetadataPath(s)) outp.Add(ModConflictDetector.NormalizeRelPath(s));
            }
        }

        public static bool ParseSlot(string detail, out string fighter, out string from, out string to)
        {
            fighter = from = to = "";
            try
            {
                int c = detail.IndexOf(':'), g = detail.IndexOf('>');
                if (c < 0 || g < c) return false;
                fighter = detail.Substring(0, c); from = detail.Substring(c + 1, g - c - 1); to = detail.Substring(g + 1);
                return true;
            }
            catch { return false; }
        }

        // Shows the review. Returns null when cancelled. Mods without recorded changes are not listed.
        public static List<ModUpdateChoiceV221> Review(List<ModChangeReviewV221> items)
        {
            LastReviewForTest = items;
            if (items == null || items.Count == 0) return new List<ModUpdateChoiceV221>();
            if (ReviewHookForTest != null) return ReviewHookForTest(items);
            if (Program.SelfTestRunV1422) return items.Select(i => new ModUpdateChoiceV221 { Mod = i.Mod }).ToList();
            List<ModUpdateChoiceV221> result = null;
            Action show = () => { result = ShowDialog(items); };
            var app = Application.Current;
            if (app != null && !app.Dispatcher.CheckAccess()) app.Dispatcher.Invoke(show); else show();
            return result;
        }

        static List<ModUpdateChoiceV221> ShowDialog(List<ModChangeReviewV221> items)
        {
            var w = new Window { Title = "Mods changed in the app", Width = 720, Height = 520, WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x24)) };
            try { if (Application.Current != null) w.Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive); } catch { }
            var root = new DockPanel { Margin = new Thickness(14) };
            var head = new TextBlock { Text = "These mods were changed in the app. By default the update goes back to the slots and sounds the mod author intended. Tick a box to keep your changes.", Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            var all = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(all, Dock.Top); root.Children.Add(all);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
            var list = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var rows = new List<Tuple<ModChangeReviewV221, CheckBox, CheckBox, CheckBox>>();
            foreach (var it in items)
            {
                var p = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                p.Children.Add(new TextBlock { Text = it.Mod, Foreground = Brushes.White, FontWeight = FontWeights.Bold });
                p.Children.Add(new TextBlock { Text = it.Summary, Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC4, 0xFF)), TextWrapping = TextWrapping.Wrap });
                var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
                var ks = new CheckBox { Content = "Keep my slot changes", Foreground = Brushes.White, Margin = new Thickness(0, 0, 14, 0), IsEnabled = it.HasSlots && it.SlotBlocked.Length == 0, Visibility = it.HasSlots ? Visibility.Visible : Visibility.Collapsed };
                var kd = new CheckBox { Content = "Keep my sound changes", Foreground = Brushes.White, Margin = new Thickness(0, 0, 14, 0), IsEnabled = it.HasSounds && it.SoundBlocked.Length == 0, Visibility = it.HasSounds ? Visibility.Visible : Visibility.Collapsed };
                var sk = new CheckBox { Content = "Skip updating this mod", Foreground = Brushes.White };
                if (it.SlotBlocked.Length > 0) ks.ToolTip = it.SlotBlocked;
                if (it.SoundBlocked.Length > 0) kd.ToolTip = it.SoundBlocked;
                ToolTipService.SetShowOnDisabled(ks, true); ToolTipService.SetShowOnDisabled(kd, true);
                line.Children.Add(ks); line.Children.Add(kd); line.Children.Add(sk);
                p.Children.Add(line);
                if (it.SlotBlocked.Length > 0) p.Children.Add(new TextBlock { Text = "Slot: " + it.SlotBlocked, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap });
                if (it.SoundBlocked.Length > 0) p.Children.Add(new TextBlock { Text = "Sounds: " + it.SoundBlocked, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap });
                list.Children.Add(p);
                rows.Add(Tuple.Create(it, ks, kd, sk));
            }
            Func<string, Action<bool>, Button> mk = (t, a) => { var b = new Button { Content = t, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(8, 2, 8, 2) }; b.Click += delegate { a(true); }; return b; };
            all.Children.Add(new TextBlock { Text = "Apply to all:", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            all.Children.Add(mk("Keep all slot changes", v => { foreach (var r in rows) if (r.Item2.IsEnabled) r.Item2.IsChecked = true; }));
            all.Children.Add(mk("Keep all sound changes", v => { foreach (var r in rows) if (r.Item3.IsEnabled) r.Item3.IsChecked = true; }));
            all.Children.Add(mk("Skip all", v => { foreach (var r in rows) r.Item4.IsChecked = true; }));
            all.Children.Add(mk("Author's files for all", v => { foreach (var r in rows) { r.Item2.IsChecked = false; r.Item3.IsChecked = false; r.Item4.IsChecked = false; } }));
            List<ModUpdateChoiceV221> res = null;
            var go = new Button { Content = "Continue update", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0), IsDefault = true };
            var cancel = new Button { Content = "Cancel", Padding = new Thickness(10, 3, 10, 3), IsCancel = true };
            go.Click += delegate
            {
                res = rows.Select(r => new ModUpdateChoiceV221 { Mod = r.Item1.Mod, KeepSlots = r.Item2.IsChecked == true && r.Item2.IsEnabled, KeepSounds = r.Item3.IsChecked == true && r.Item3.IsEnabled, Skip = r.Item4.IsChecked == true }).ToList();
                w.DialogResult = true;
            };
            buttons.Children.Add(go); buttons.Children.Add(cancel);
            w.Content = root;
            w.ShowDialog();
            return res;
        }

        // Re-applies recorded changes to the updated mod folder (local path). Returns notes.
        public static List<string> Reapply(string modName, string modDir, ModUpdateChoiceV221 choice)
        {
            var notes = new List<string>();
            var ch = SoundChangeManifestV221.For(modName);
            if (choice.KeepSounds)
            {
                foreach (var c in ch.Where(x => x[1] == "sound-replaced" || x[1] == "sound-added"))
                {
                    string rel = c[2].Split('#')[0];
                    string src = SoundEditV221.UserCopy(modName, rel);
                    string dst = Path.Combine(modDir, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(src)) { notes.Add("Could not keep " + rel + ": saved copy missing."); continue; }
                    if (c[1] == "sound-replaced" && !File.Exists(dst)) { notes.Add("Could not keep " + rel + ": not in the updated mod."); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(src, dst, true);
                    bool ok = FilesEqual(src, dst);
                    notes.Add((ok ? "Kept " : "Could not verify ") + rel + ".");
                }
                foreach (var c in ch.Where(x => x[1] == "sound-deleted"))
                {
                    string dst = Path.Combine(modDir, c[2].Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(dst)) File.Delete(dst);
                    notes.Add(File.Exists(dst) ? "Could not delete " + c[2] + "." : "Kept deleted " + c[2] + ".");
                }
                foreach (var c in ch.Where(x => x[1] == "sound-disabled"))
                {
                    string dst = Path.Combine(modDir, c[2].Replace('/', Path.DirectorySeparatorChar));
                    string dis = Path.Combine(Path.GetDirectoryName(dst), "." + Path.GetFileName(dst));
                    if (File.Exists(dst) && !File.Exists(dis)) File.Move(dst, dis);
                    notes.Add(File.Exists(dis) ? "Kept disabled " + c[2] + "." : "Could not disable " + c[2] + ".");
                }
            }
            if (choice.KeepSlots)
            {
                foreach (var c in ch.Where(x => x[1] == "slot"))
                {
                    string fighter, from, to;
                    if (!ParseSlot(c[2], out fighter, out from, out to)) continue;
                    if (SlotPresent(modDir, fighter, to) && !SlotPresent(modDir, fighter, from)) { notes.Add("Slot " + to + " already in place for " + fighter + "."); continue; }
                    var r = ModLinkEngine.ApplySlotRemaps(modDir, new List<SlotRemapRequest> { new SlotRemapRequest { Fighter = fighter, FromSlot = from, ToSlot = to } }, null);
                    notes.Add(r != null && r.Ok ? "Kept slot move " + from + " to " + to + " for " + fighter + "." : "Could not re-apply slot move " + from + " to " + to + ".");
                }
            }
            if (!choice.KeepSounds && !choice.KeepSlots) SoundChangeManifestV221.ClearMod(modName);
            else
            {
                // forget the kinds that were not kept
                if (!choice.KeepSounds) SoundChangeManifestV221.ClearSounds(modName);
            }
            SoundBankV2120.ClearCache();
            return notes;
        }

        static bool FilesEqual(string a, string b)
        {
            try
            {
                byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
                return x.Length == y.Length && x.SequenceEqual(y);
            }
            catch { return false; }
        }

        static void DownloadTree(IPushTarget target, string rel, string local)
        {
            Directory.CreateDirectory(local);
            foreach (var e in target.List(rel) ?? new List<FsEntry>())
            {
                if (e.Name == "." || e.Name == "..") continue;
                if (e.IsDir) DownloadTree(target, rel + "/" + e.Name, Path.Combine(local, e.Name));
                else target.Get(rel + "/" + e.Name, Path.Combine(local, e.Name));
            }
        }

        static void UploadTree(IPushTarget target, string local, string rel, string baseLocal, Dictionary<string, long> before)
        {
            foreach (string d in Directory.GetDirectories(local)) { target.MakeDir(rel + "/" + Path.GetFileName(d)); UploadTree(target, d, rel + "/" + Path.GetFileName(d), baseLocal, before); }
            foreach (string f in Directory.GetFiles(local))
            {
                string r = rel + "/" + Path.GetFileName(f);
                long old;
                if (before.TryGetValue(r, out old) && old == new FileInfo(f).Length && !Changed(f, r)) { }
                target.Put(r, f);
            }
            // files removed locally (deleted sounds) are removed remotely
            foreach (var e in target.List(rel) ?? new List<FsEntry>())
            {
                if (e.IsDir || e.Name == "." || e.Name == "..") continue;
                if (!File.Exists(Path.Combine(local, e.Name))) target.DeleteFile(rel + "/" + e.Name);
            }
        }
        static bool Changed(string f, string r) { return true; }

        // After the update was written: re-apply kept changes and verify. The pre-update mod is already in the automatic backup.
        public static string AfterUpdate(string modFolder, string remoteBase, IPushTarget target, ModUpdateChoiceV221 choice, Action<string> log)
        {
            try
            {
                if (choice == null) return "";
                var sd = target as SdPushTarget;
                List<string> notes;
                if (sd != null)
                {
                    string dir = Path.Combine(sd.LocalRoot, remoteBase.Replace('/', Path.DirectorySeparatorChar));
                    if (EmulatorModeV200.On) { string m = EmulatorModeV200.Map(sd.LocalRoot, remoteBase); if (m != null) dir = m; }
                    notes = Reapply(modFolder, dir, choice);
                }
                else
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "sua_keep_v221_" + Guid.NewGuid().ToString("N"), modFolder);
                    DownloadTree(target, remoteBase, tmp);
                    notes = Reapply(modFolder, tmp, choice);
                    if (choice.KeepSlots || choice.KeepSounds) UploadTree(target, tmp, remoteBase, tmp, new Dictionary<string, long>());
                    try { Directory.Delete(Path.GetDirectoryName(tmp), true); } catch { }
                }
                return notes.Count > 0 ? "Your changes: " + string.Join(" ", notes.ToArray()) : "";
            }
            catch (Exception ex) { return "Could not re-apply your changes: " + ex.Message + " The pre-update mod is in the automatic backup."; }
        }

        // Called by the cosmetic mod updater before it writes anything. Returns false to abort (skip or cancel).
        public static bool BeforeUpdate(string modFolder, string updatedSourceDir, Action<string> log, out ModUpdateChoiceV221 choice, out string message)
        {
            return BeforeUpdate(modFolder, updatedSourceDir, null, log, out choice, out message);
        }

        public static bool BeforeUpdate(string modFolder, string updatedSourceDir, IPushTarget target, Action<string> log, out ModUpdateChoiceV221 choice, out string message)
        {
            choice = null; message = "";
            try
            {
                var review = BuildReview(new[] { modFolder }, updatedSourceDir, modFolder, target);
                if (review.Count == 0) return true;
                var choices = Review(review);
                if (choices == null) { message = "Update cancelled in the review of mods changed in the app. Nothing was written."; return false; }
                choice = choices.FirstOrDefault(c => string.Equals(c.Mod, modFolder, StringComparison.OrdinalIgnoreCase));
                if (choice != null && choice.Skip) { message = "Skipped updating " + modFolder + " (your changes were kept as they are). Nothing was written."; return false; }
                return true;
            }
            catch (Exception ex) { if (log != null) log("Change review failed: " + ex.Message); return true; }
        }
    }
}
