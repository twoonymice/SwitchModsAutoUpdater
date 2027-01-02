// v2.2.18 (Eric): when a worthwhile check would go over the 60 s budget, the download size cap, or the 120 MB RAR cap,
// ask the user to allow the extra download time instead of silently skipping it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    public class ExtraCheckV2218
    {
        public string Folder = "";
        public string Reason = "";
        public long Bytes;
        public ComponentRow Row;
    }

    public static class ExtraCheckConsentV2218
    {
        public const string AlwaysKey = "extra_check_always_bytes";
        [ThreadStatic] static List<ExtraCheckV2218> pending;
        [ThreadStatic] static string folder;
        [ThreadStatic] static ComponentRow row;
        [ThreadStatic] public static bool AllowExtraNow;     // set while re-running a mod the user allowed
        public static volatile bool BatchMode;         // Deep Scan All / background: collect, ask at the end
        static readonly object gate = new object();
        static readonly List<ExtraCheckV2218> batch = new List<ExtraCheckV2218>();
        static readonly List<ExtraCheckV2218> last = new List<ExtraCheckV2218>();
        public static Func<string, int> PromptHookForTest;    // returns 0 allow once, 1 always, 2 skip
        public static long FreeBytesOverrideForTest = -1;
        public static long AlwaysOverrideForTest = -1;

        public static void BeginMod(ComponentRow r, string f)
        {
            pending = new List<ExtraCheckV2218>();
            row = r;
            folder = f ?? (r != null ? (r.ModFolder ?? r.Component ?? "") : "");
        }

        public static List<ExtraCheckV2218> EndMod()
        {
            var list = pending ?? new List<ExtraCheckV2218>();
            pending = null;
            if (BatchMode && list.Count > 0)
                lock (gate) foreach (var p in list) if (!batch.Any(b => b.Folder == p.Folder)) batch.Add(p);
            lock (gate)
            {
                last.RemoveAll(p => string.Equals(p.Folder, folder ?? "", StringComparison.OrdinalIgnoreCase));
                last.AddRange(list);
            }
            return list;
        }

        public static List<ExtraCheckV2218> TakeLast(string f)
        {
            lock (gate)
            {
                var l = last.Where(p => string.Equals(p.Folder, f ?? "", StringComparison.OrdinalIgnoreCase)).ToList();
                last.RemoveAll(p => string.Equals(p.Folder, f ?? "", StringComparison.OrdinalIgnoreCase));
                return l;
            }
        }

        public static List<ExtraCheckV2218> TakeBatch()
        {
            lock (gate) { var l = batch.ToList(); batch.Clear(); return l; }
        }

        public static void Note(string reason, long bytes)
        {
            if (AllowExtraNow || pending == null) return;
            if (pending.Any(p => p.Bytes == bytes && p.Reason == reason)) return;
            pending.Add(new ExtraCheckV2218 { Folder = folder ?? "", Reason = reason ?? "", Bytes = Math.Max(0, bytes), Row = row });
        }

        public static long AlwaysBytes()
        {
            if (AlwaysOverrideForTest >= 0) return AlwaysOverrideForTest;
            try { return (long)UiPrefsV166.ReadNumberV2217(AlwaysKey, 0); } catch { return 0; }
        }

        public static void SetAlwaysBytes(long bytes)
        {
            if (AlwaysOverrideForTest >= 0) { AlwaysOverrideForTest = bytes; return; }
            try { UiPrefsV166.WriteNumberV2217(AlwaysKey, bytes); } catch { }
        }

        public static long FreeBytes()
        {
            if (FreeBytesOverrideForTest >= 0) return FreeBytesOverrideForTest;
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Path.GetTempPath()))).AvailableFreeSpace; } catch { return long.MaxValue; }
        }

        public static long LowDiskBytes()
        {
            try { return (long)StorageJanitorV2218.Limits().LowDiskGb * 1024L * 1024L * 1024L; } catch { return 2L * 1024 * 1024 * 1024; }
        }

        public static void LiftBudgetForAllowedDownload()
        {
            DeepFileMatchV2211.BudgetDeadlineUtc = DateTime.MaxValue;
        }

        public static bool LowDiskBlocks(long needed) { return FreeBytes() - needed < LowDiskBytes(); }

        // True when the extra download may proceed without asking.
        public static bool PreApproved(long bytes)
        {
            if (AllowExtraNow) return !LowDiskBlocks(bytes);
            long always = AlwaysBytes();
            return always > 0 && bytes <= always && !LowDiskBlocks(bytes);
        }

        static string Mb(long b) { return (b / 1048576.0).ToString(b >= 100L * 1048576 ? "0" : "0.0", CultureInfo.InvariantCulture) + " MB"; }
        static string Gb(long b) { return (b / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB"; }

        public static string TimeText(long bytes)
        {
            try
            {
                if (AutoLimitsV2218.SpeedKnown("net") && AutoLimitsV2218.SpeedBps("net") > 0)
                {
                    double s = bytes / AutoLimitsV2218.SpeedBps("net");
                    if (s < 60) return "about " + Math.Max(1, (int)Math.Ceiling(s)) + " s";
                    return "about " + (int)Math.Ceiling(s / 60.0) + " min";
                }
            }
            catch { }
            return "time unknown until download speed is measured";
        }

        public static string Describe(List<ExtraCheckV2218> list, bool batchPrompt)
        {
            long bytes = list.Sum(p => p.Bytes);
            long free = FreeBytes();
            string s;
            if (batchPrompt)
                s = list.Count + (list.Count == 1 ? " mod" : " mods") + " could be checked more thoroughly: " + Mb(bytes) + " total, " + TimeText(bytes)
                    + ", needs " + Mb(bytes) + " free temporarily.";
            else
                s = "A more thorough check of \"" + list[0].Folder + "\" needs an extra download of about " + Mb(bytes) + ", " + TimeText(bytes) + ".";
            s += "\n\nIt uses " + Mb(bytes) + " of temporary storage. You have " + Gb(free) + " free. The temp file is deleted right after the check.";
            if (LowDiskBlocks(bytes))
                s += "\n\nAllowing this would leave less than " + Gb(LowDiskBytes()) + " free, so it can't be allowed right now.";
            return s;
        }

        // Shows the prompt. Returns true if the user allowed the extra check.
        public static bool Ask(Window owner, List<ExtraCheckV2218> list, bool batchPrompt)
        {
            if (list == null || list.Count == 0) return false;
            long bytes = list.Sum(p => p.Bytes);
            bool blocked = LowDiskBlocks(bytes);
            int choice = 2;
            if (PromptHookForTest != null) choice = PromptHookForTest(Describe(list, batchPrompt));
            else
            {
                var w = new Window
                {
                    Title = "Allow extra download time?",
                    Width = 520, SizeToContent = SizeToContent.Height, WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                    ResizeMode = ResizeMode.NoResize, ShowInTaskbar = owner == null
                };
                if (owner != null) try { w.Owner = owner; } catch { }
                w.Loaded += (s, e) => { try { w.Topmost = true; w.Activate(); w.Topmost = false; } catch { } };
                var panel = new StackPanel { Margin = new Thickness(16) };
                panel.Children.Add(new TextBlock { Text = Describe(list, batchPrompt), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                Action<string, int, bool> add = (text, value, enabled) =>
                {
                    var b = new Button { Content = text, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4), IsEnabled = enabled };
                    b.Click += (s, e) => { choice = value; w.Close(); };
                    buttons.Children.Add(b);
                };
                if (batchPrompt) add("Check now", 0, !blocked);
                else
                {
                    add("Allow once", 0, !blocked);
                    add("Always allow up to " + Mb(bytes), 1, !blocked);
                }
                add("Skip", 2, true);
                panel.Children.Add(buttons);
                w.Content = panel;
                w.ShowDialog();
            }
            if (blocked || choice == 2) return false;
            if (choice == 1) SetAlwaysBytes(Math.Max(AlwaysBytes(), bytes));
            return choice == 0 || choice == 1;
        }
    }
}
