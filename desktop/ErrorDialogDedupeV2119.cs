// v2.1.19: the global error handler no longer stacks identical modal dialogs.
// An identical message that is already showing, or that was shown within the last few seconds, is logged only.
// Distinct errors still get their own dialog.
using System;
using System.Collections.Generic;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static class ErrorDialogDedupeV2119
    {
        public static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(5);
        static readonly object gate = new object();
        static readonly HashSet<string> showing = new HashSet<string>(StringComparer.Ordinal);
        static readonly Dictionary<string, DateTime> lastShown = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        // Test hook: when set, it replaces the modal MessageBox (self-tests never show a modal dialog).
        public static Action<string> ShowHookForTest;
        public static int ShownForTest;
        public static int SuppressedForTest;

        public static void ResetForTest()
        {
            lock (gate) { showing.Clear(); lastShown.Clear(); }
            ShownForTest = 0;
            SuppressedForTest = 0;
        }

        // Returns true when a dialog should be shown for this message.
        public static bool ShouldShow(string message, DateTime nowUtc)
        {
            string m = message ?? "";
            lock (gate)
            {
                if (showing.Contains(m)) return false;
                DateTime t;
                if (lastShown.TryGetValue(m, out t) && nowUtc - t < RepeatWindow) return false;
                return true;
            }
        }

        public static void Show(string message)
        {
            string m = message ?? "";
            if (!ShouldShow(m, DateTime.UtcNow))
            {
                SuppressedForTest++;
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(Program.BaseDir, "desktop_app_error.log"), DateTime.Now + " (repeat suppressed) " + m + "\r\n"); } catch { }
                return;
            }
            lock (gate) { showing.Add(m); }
            ShownForTest++;
            try
            {
                string text = "Switch Mods Auto-Updater hit an error:\n" + m;
                if (ShowHookForTest != null) ShowHookForTest(text);
                else if (!Program.SelfTestRunV1422) MessageBox.Show(text, "Switch Mods Auto-Updater");
            }
            finally
            {
                lock (gate)
                {
                    showing.Remove(m);
                    lastShown[m] = DateTime.UtcNow;
                    if (lastShown.Count > 50) lastShown.Clear();
                }
            }
        }
    }
}
