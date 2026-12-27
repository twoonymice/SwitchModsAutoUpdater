// v1.7.57: Startup popup when a newer app version is available, so users who
// forget the Update App button still find out. Background check only (reuses
// SelfUpdater.CheckLatest, already cache-busted); v1.7.98 runs immediately
// and gates mod loading for up to 5s (see MainWindow startup gate);
// failures are silent. "Don't show for this version" persists the dismissed
// tag in updater_config.json (dismissed_app_update_tag) via AppSettings.
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class AppUpdatePopupV1757
    {
        static bool started;   // at most once per launch

        public static string NormalizeTag(string tag)
        {
            string t = (tag ?? "").Trim();
            if (t.StartsWith("v", StringComparison.OrdinalIgnoreCase)) t = t.Substring(1).Trim();
            return t;
        }

        // Pure decision: popup only when an update is available and this exact
        // version was not dismissed. A newer tag than the dismissed one shows again.
        public static bool ShouldShow(string latestTag, string dismissedTag, bool updateAvailable)
        {
            if (!updateAvailable) return false;
            string latest = NormalizeTag(latestTag);
            if (latest.Length == 0) return false;
            return !string.Equals(latest, NormalizeTag(dismissedTag), StringComparison.OrdinalIgnoreCase);
        }

        // v1.7.98: onGateResolved(autoHandled) fires exactly once when the
        // startup gate may decide: autoHandled=true keeps mods gated while
        // auto-update installs/restarts; false releases startup at once.
        public static void StartStartupCheck(Window owner, Action openSelfUpdate, Action<string> log, Action<AppReleaseInfo> onChecked = null, Func<AppReleaseInfo, bool> tryAutoUpdate = null, Action<bool> onGateResolved = null)
        {
            if (started || owner == null) { if (onGateResolved != null) { try { onGateResolved(false); } catch { } } return; }
            started = true;
            bool gateResolved = false;
            Action<bool> resolveGate = delegate(bool autoHandled)
            {
                if (gateResolved) return;
                gateResolved = true;
                if (onGateResolved == null) return;
                try { owner.Dispatcher.BeginInvoke(new Action(() => { try { onGateResolved(autoHandled); } catch { } })); } catch { }
            };
            var t = new Thread(() =>
            {
                try
                {
                    // v1.7.98: NO startup delay - check immediately, before
                    // mods load (gate in MainWindow, 5s max wait).
                    var info = SelfUpdater.CheckLatest();
                    if (onChecked != null && info != null) { try { owner.Dispatcher.BeginInvoke(new Action(() => { try { onChecked(info); } catch { } })); } catch { } }   // v1.7.81: refresh badge/button
                    if (info == null || !string.IsNullOrEmpty(info.Error)) { resolveGate(false); return; }
                    // v1.7.82: auto-update on start (default on). If the handler
                    // takes it (installing, or waiting out a busy state), no popup;
                    // its failure path notifies itself, never silent.
                    if (tryAutoUpdate != null && info.UpdateAvailable)
                    {
                        bool handled = false;
                        try { owner.Dispatcher.Invoke(new Action(() => { try { handled = tryAutoUpdate(info); } catch { } })); } catch { }
                        if (handled) { resolveGate(true); return; }   // v1.7.98: keep gate closed until swap/failure
                    }
                    string dismissed = "";
                    try { dismissed = AppSettings.Load().DismissedAppUpdateTag ?? ""; } catch { }
                    if (!ShouldShow(info.LatestTag, dismissed, info.UpdateAvailable)) { resolveGate(false); return; }
                    string tag = info.LatestTag;
                    resolveGate(false);   // v1.7.98: popup path resumes startup immediately
                    owner.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (log != null) log("App update available: " + tag + " (installed v" + RemoteSources.AppVersion + ").");
                            // v1.8.2: single-popup discipline (same tag skipped, newer replaces older).
                            ShowUpdatePopupV182(owner, tag, openSelfUpdate);
                        }
                        catch { }
                    }));
                }
                catch { resolveGate(false); }   // silent failure; never leave startup gated
            });
            t.IsBackground = true;
            t.Start();
        }
    }


        // v1.8.2: track every open app-update popup so the 30-minute idle
        // check (and startup / auto-update fallbacks) never stack windows.
        static readonly System.Collections.Generic.List<AppUpdateAvailableDialogV1757> openUpdatePopupsV182 = new System.Collections.Generic.List<AppUpdateAvailableDialogV1757>();
        static bool showingUpdatePopupV182;

        public static int OpenUpdatePopupCountV182
        {
            get { PruneClosedUpdatePopupsV182(); return openUpdatePopupsV182.Count; }
        }

        public static string OpenUpdatePopupTagV182
        {
            get
            {
                PruneClosedUpdatePopupsV182();
                if (openUpdatePopupsV182.Count == 0) return "";
                return openUpdatePopupsV182[openUpdatePopupsV182.Count - 1].LatestTagV182 ?? "";
            }
        }

        static bool IsUpdatePopupOpenV182(AppUpdateAvailableDialogV1757 w)
        {
            if (w == null) return false;
            try { return w.IsLoaded; } catch { return false; }
        }

        static void PruneClosedUpdatePopupsV182()
        {
            for (int i = openUpdatePopupsV182.Count - 1; i >= 0; i--)
            {
                if (!IsUpdatePopupOpenV182(openUpdatePopupsV182[i])) openUpdatePopupsV182.RemoveAt(i);
            }
            try
            {
                if (Application.Current == null) return;
                foreach (Window w in Application.Current.Windows)
                {
                    var dlg = w as AppUpdateAvailableDialogV1757;
                    if (dlg == null || !IsUpdatePopupOpenV182(dlg)) continue;
                    if (!openUpdatePopupsV182.Contains(dlg)) openUpdatePopupsV182.Add(dlg);
                }
            }
            catch { }
        }

        // Close every open app-update popup. Programmatic Close does not
        // write dismissed_app_update_tag (only the "Don't show" button does).
        public static void ClosePreviousUpdatePopupsV182()
        {
            PruneClosedUpdatePopupsV182();
            var snap = new System.Collections.Generic.List<AppUpdateAvailableDialogV1757>(openUpdatePopupsV182);
            for (int i = 0; i < snap.Count; i++)
            {
                try { snap[i].Close(); } catch { }
            }
            PruneClosedUpdatePopupsV182();
        }

        static void TrackUpdatePopupV182(AppUpdateAvailableDialogV1757 dlg)
        {
            if (dlg == null) return;
            if (!openUpdatePopupsV182.Contains(dlg)) openUpdatePopupsV182.Add(dlg);
            dlg.Closed += delegate
            {
                openUpdatePopupsV182.Remove(dlg);
            };
        }

        // Show at most one app-update popup.
        // Same normalized tag already open: keep that window, close extras.
        // Newer tag while an older popup is open: close the older ones, show the new tag.
        // Older tag while a newer popup is open: leave the newer popup alone.
        public static AppUpdateAvailableDialogV1757 ShowUpdatePopupV182(Window owner, string latestTag, Action openSelfUpdate)
        {
            string tag = NormalizeTag(latestTag);
            if (tag.Length == 0) return null;
            if (owner != null && !owner.Dispatcher.CheckAccess())
            {
                AppUpdateAvailableDialogV1757 marshaled = null;
                owner.Dispatcher.Invoke(new Action(delegate { marshaled = ShowUpdatePopupV182(owner, latestTag, openSelfUpdate); }));
                return marshaled;
            }
            if (showingUpdatePopupV182)
            {
                PruneClosedUpdatePopupsV182();
                return openUpdatePopupsV182.Count > 0 ? openUpdatePopupsV182[openUpdatePopupsV182.Count - 1] : null;
            }
            showingUpdatePopupV182 = true;
            try
            {
                PruneClosedUpdatePopupsV182();
                AppUpdateAvailableDialogV1757 same = null;
                AppUpdateAvailableDialogV1757 newer = null;
                for (int i = 0; i < openUpdatePopupsV182.Count; i++)
                {
                    var w = openUpdatePopupsV182[i];
                    int cmp = CompanionVersionCheckerV180.CompareVersions(w.LatestTagV182, tag);
                    if (cmp == 0 && same == null) same = w;
                    else if (cmp > 0 && newer == null) newer = w;
                }
                if (newer != null)
                {
                    var snap = new System.Collections.Generic.List<AppUpdateAvailableDialogV1757>(openUpdatePopupsV182);
                    for (int i = 0; i < snap.Count; i++)
                    {
                        if (object.ReferenceEquals(snap[i], newer)) continue;
                        try { snap[i].Close(); } catch { }
                    }
                    PruneClosedUpdatePopupsV182();
                    return newer;
                }
                if (same != null)
                {
                    var snap = new System.Collections.Generic.List<AppUpdateAvailableDialogV1757>(openUpdatePopupsV182);
                    for (int i = 0; i < snap.Count; i++)
                    {
                        if (object.ReferenceEquals(snap[i], same)) continue;
                        try { snap[i].Close(); } catch { }
                    }
                    PruneClosedUpdatePopupsV182();
                    try { same.Activate(); } catch { }
                    return same;
                }
                ClosePreviousUpdatePopupsV182();
                var dlg = new AppUpdateAvailableDialogV1757(owner, tag, openSelfUpdate);
                TrackUpdatePopupV182(dlg);
                dlg.Show();   // modeless: never blocks the main window
                return dlg;
            }
            finally { showingUpdatePopupV182 = false; }
        }

    public class AppUpdateAvailableDialogV1757 : Window
    {
        // Same dark theme as SelfUpdateDialog.
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x4D));

        public string LatestTagV182 = "";

        public AppUpdateAvailableDialogV1757(Window owner, string latestTag, Action openSelfUpdate)
        {
            string tag = AppUpdatePopupV1757.NormalizeTag(latestTag);
            LatestTagV182 = tag;
            Title = "App Update Available";
            Width = 460; SizeToContent = SizeToContent.Height;
            Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            ResizeMode = ResizeMode.NoResize;

            var root = new StackPanel { Margin = new Thickness(18) };
            root.Children.Add(new TextBlock
            {
                Text = "Update available: v" + tag + " (you have v" + RemoteSources.AppVersion + ")",
                FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Amber, TextWrapping = TextWrapping.Wrap
            });
            var box = new Border { Background = Panel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12), Margin = new Thickness(0, 10, 0, 12) };
            box.Child = new TextBlock
            {
                Text = "A newer version of Switch Mods Auto-Updater is on GitHub. Update Now opens the updater, which downloads, swaps the exe, and relaunches automatically. Your settings are preserved.",
                Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap
            };
            root.Children.Add(box);

            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var dontShowBtn = MakeBtn("Don't show for this version", false);
            dontShowBtn.Click += (s, e) =>
            {
                try
                {
                    var cfg = AppSettings.Load();
                    cfg.DismissedAppUpdateTag = "v" + tag;
                    cfg.Save();
                }
                catch { }
                Close();
            };
            var laterBtn = MakeBtn("Later", false);
            laterBtn.IsCancel = true;
            laterBtn.Click += (s, e) => Close();
            var updateBtn = MakeBtn("Update Now", true);
            updateBtn.IsDefault = true;
            updateBtn.Click += (s, e) => { Close(); if (openSelfUpdate != null) openSelfUpdate(); };
            row.Children.Add(dontShowBtn);
            row.Children.Add(laterBtn);
            row.Children.Add(updateBtn);
            root.Children.Add(row);
            Content = root;
        }

        Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(8, 0, 0, 0),
                Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
            };
            var st = new Style(typeof(Border));
            st.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(6)));
            b.Resources.Add(typeof(Border), st);
            return b;
        }
    }
}
