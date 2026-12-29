// v1.7.27: per-mod Revert — local backup iterations + previous public releases,
// plus revert-all per batch group (organized by batch date/time).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class RevertEngineV1727
    {
        public class LocalIteration
        {
            public BackupInfo Batch; public string FromVersion = "", ToVersion = "";
            public string Label { get { return (Batch.CreatedAt.Length > 0 ? Batch.CreatedAt : Batch.Name) + "  —  back to " + (FromVersion.Length > 0 ? FromVersion : "previous files") + (ToVersion.Length > 0 ? " (before " + ToVersion + ")" : ""); } }
        }

        // Local iterations for one mod, newest batch first. Only batches that actually
        // backed up files for this mod count.
        public static List<LocalIteration> LocalFor(string itemName)
        {
            var res = new List<LocalIteration>();
            foreach (var b in BackupManager.List())
            {
                foreach (var line in b.Items)
                {
                    var p = line.Split('\t');
                    if (p.Length >= 1 && p[0].Equals(itemName, StringComparison.OrdinalIgnoreCase)
                        && b.ItemFiles.Any(f => f.Split('\t')[0].Equals(itemName, StringComparison.OrdinalIgnoreCase)))
                        res.Add(new LocalIteration { Batch = b, FromVersion = p.Length > 1 ? p[1] : "", ToVersion = p.Length > 2 ? p[2] : "" });
                }
            }
            return res;
        }

        // Batch groups (newest first) where EVERY updated mod has backed-up files —
        // those can be reverted all-at-once.
        public static List<BackupInfo> RevertAllBatches()
        {
            return BackupManager.List().Where(b => b.Items.Count > 0 && b.Items.All(line =>
            {
                string n = line.Split('\t')[0];
                return b.ItemFiles.Any(f => f.Split('\t')[0].Equals(n, StringComparison.OrdinalIgnoreCase));
            })).ToList();
        }

        // Previous public release tags from the repo's releases page (newest first).
        public static List<string> ParseReleaseTags(string html, string repo)
        {
            var tags = new List<string>();
            foreach (Match m in Regex.Matches(html ?? "", "href=\"/" + Regex.Escape(repo) + "/releases/tag/([^\"]+)\"", RegexOptions.IgnoreCase))
            {
                string t = Uri.UnescapeDataString(m.Groups[1].Value);
                if (!tags.Contains(t)) tags.Add(t);
            }
            return tags;
        }

        public static List<string> FetchReleaseTags(string repo)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://github.com/" + repo + "/releases");
                req.UserAgent = "SwitchModsAutoUpdater"; req.Timeout = 20000;
                using (var resp = req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                    return ParseReleaseTags(sr.ReadToEnd(), repo);
            }
            catch { return new List<string>(); }
        }

        // Online options to show: drop the current/latest tag and any version already
        // available offline (local copy preferred — no download needed).
        public static List<string> OnlineToShow(List<string> tags, string installed, List<LocalIteration> local)
        {
            Func<string, string> Norm = v => (v ?? "").Trim().TrimStart('v', 'V').ToLowerInvariant();
            var haveLocal = new HashSet<string>(local.Select(l => Norm(l.FromVersion)));
            return tags.Where(t => Norm(t) != Norm(installed) && !haveLocal.Contains(Norm(t))).Take(10).ToList();
        }
    }

    public class RevertDialogV1727 : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B));
        static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27));
        static readonly Brush Panel2 = new SolidColorBrush(Color.FromRgb(0x25, 0x29, 0x33));
        static readonly Brush Fg = new SolidColorBrush(Color.FromRgb(0xE6, 0xE8, 0xEE));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB2));
        static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));

        readonly ComponentRow row;
        readonly Func<ISwitchFs> openTarget;
        readonly Action<string> log;
        readonly Action onDone;
        TextBlock status;
        StackPanel body;
        bool busy;

        public RevertDialogV1727(Window owner, ComponentRow row, Func<ISwitchFs> openTarget, Action<string> log, Action onDone)
        {
            this.row = row; this.openTarget = openTarget; this.log = log; this.onDone = onDone;
            Title = "Revert — " + row.Component; Width = 720; Height = 600; Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; UiThemeV1423.ApplyToWindow(this);
            Background = Bg; Foreground = Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            var root = new DockPanel { Margin = new Thickness(16) };
            var head = new StackPanel();
            head.Children.Add(new TextBlock { Text = "Revert " + row.Component, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Fg });
            head.Children.Add(new TextBlock { Text = "Installed: " + (row.Installed.Length > 0 ? row.Installed : "?") + ". Pick a previous version below. Local backups restore instantly with no download; online releases are fetched from " + ((row.Repo ?? "").Length > 0 ? row.Repo : "the source") + ". Current files are backed up first either way.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            var bottom = new StackPanel();
            status = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
            bottom.Children.Add(status);
            var close = Btn("Close", false, (s, e) => Close()); close.IsCancel = true; close.HorizontalAlignment = HorizontalAlignment.Right;
            bottom.Children.Add(close);
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
            body = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = root;
            Build();
        }

        Button Btn(string t, bool primary, RoutedEventHandler h)
        {
            var b = new Button { Content = t, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), Foreground = Fg, Background = primary ? Accent : Panel2, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += h; return b;
        }

        void Section(string title)
        {
            body.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, Foreground = Fg, Margin = new Thickness(0, 12, 0, 4) });
        }

        void OptionRow(string label, string btnText, Action act)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var b = Btn(btnText, true, (s, e) => { if (!busy) act(); });
            DockPanel.SetDock(b, Dock.Right); dp.Children.Add(b);
            dp.Children.Add(new TextBlock { Text = label, Foreground = Fg, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            body.Children.Add(new Border { Child = dp, Background = Panel, Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 4) });
        }

        void Build()
        {
            var local = RevertEngineV1727.LocalFor(row.Component);
            Section("Backed up on this PC (offline)");
            if (local.Count == 0) body.Children.Add(new TextBlock { Text = "No local backup of a previous version yet — backups are kept for the last 3 batch pushes or 50 updated mods, whichever reaches further.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            foreach (var li in local)
            {
                var cap = li;
                OptionRow(li.Label, "Revert", () => Confirm("Revert " + row.Component + " to the files backed up " + cap.Batch.CreatedAt + "?", () => RunLocal(cap)));
            }

            Section("Previous public releases (online)");
            if ((row.Repo ?? "").Length == 0)
                body.Children.Add(new TextBlock { Text = "No public release source is linked for this mod, so only local backups can be used.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            else
            {
                var holder = new TextBlock { Text = "Checking " + row.Repo + " releases…", Foreground = Muted };
                body.Children.Add(holder);
                var localCap = local;
                var t = new Thread(() =>
                {
                    var tags = RevertEngineV1727.FetchReleaseTags(row.Repo);
                    var show = RevertEngineV1727.OnlineToShow(tags, row.Installed, localCap);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        body.Children.Remove(holder);
                        if (show.Count == 0)
                        {
                            body.Children.Add(new TextBlock { Text = tags.Count == 0 ? "Couldn't fetch previous releases (offline or source unavailable) — local backups above still work." : "No other public releases to revert to" + (localCap.Count > 0 ? " (versions you already have backed up are listed above instead)" : "") + ".", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
                            return;
                        }
                        // insert online options before the revert-all section: simplest is append
                        // then rebuild order is acceptable since this section header precedes them
                        // only when revert-all hasn't rendered yet — render revert-all after.
                        foreach (var tag in show)
                        {
                            string cap = tag;
                            OptionRow(cap + "  —  download from " + row.Repo, "Revert", () => Confirm("Download and install " + row.Component + " " + cap + "?", () => RunOnline(cap)));
                        }
                        BuildRevertAll();
                    }));
                });
                t.IsBackground = true; t.Start();
                return;   // revert-all renders after online check so sections stay in order
            }
            BuildRevertAll();
        }

        void BuildRevertAll()
        {
            Section("Revert a whole batch");
            var batches = RevertEngineV1727.RevertAllBatches();
            if (batches.Count == 0)
            {
                body.Children.Add(new TextBlock { Text = "No batch has backups for every mod it updated yet.", Foreground = Muted, TextWrapping = TextWrapping.Wrap });
                return;
            }
            foreach (var b in batches)
            {
                var cap = b;
                var names = b.Items.Select(l => l.Split('\t')[0]).ToList();
                OptionRow((b.CreatedAt.Length > 0 ? b.CreatedAt : b.Name) + "  —  " + names.Count + " mod(s): " + string.Join(", ", names.ToArray()),
                    "Revert all", () => Confirm("Revert all " + names.Count + " mod(s) from the " + cap.CreatedAt + " batch to their previous versions?", () => RunBatch(cap)));
            }
        }

        void Confirm(string msg, Action act)
        {
            if (MessageBox.Show(this, msg + "\n\nCurrent files are backed up first, and the Smash heartbeat guard runs before anything changes.", "Revert", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) act();
        }

        IPushTarget Target()
        {
            ISwitchFs fs = null; try { fs = openTarget(); } catch { }
            return fs != null ? PushEngine.Wrap(fs, null) : null;
        }

        void RunAsync(Func<string> work)
        {
            busy = true; status.Text = "Working…";
            if (!MainWriteNotifierV1435.TryBegin(Owner, "Reverting")) { status.Text = "⚠ Another SD write is already running. Wait for it to finish."; busy = false; return; }   // v1.7.37 gate
            var t = new Thread(() =>
            {
                string msg;
                try { msg = work(); } catch (Exception ex) { msg = "Failed: " + ex.Message; }
                Dispatcher.BeginInvoke(new Action(() => { MainWriteNotifierV1435.End(Owner); busy = false; status.Text = msg; if (log != null) log(msg); ModStateBusV2121.PublishFiles(row, "revert"); if (onDone != null) onDone(); }));
            });
            t.IsBackground = true; t.Start();
        }

        void RunLocal(RevertEngineV1727.LocalIteration li)
        {
            RunAsync(() =>
            {
                var target = Target();
                var res = BackupManager.RestoreItem(li.Batch.Dir, row.Component, target, m => { if (log != null) log(m); });
                return res.Message;
            });
        }

        void RunBatch(BackupInfo batch)
        {
            RunAsync(() =>
            {
                var target = Target();
                if (target == null) return "Could not connect to the Switch.";
                int ok = 0, fail = 0;
                foreach (var line in batch.Items)
                {
                    string n = line.Split('\t')[0];
                    var res = BackupManager.RestoreItem(batch.Dir, n, target, m => { if (log != null) log(m); });
                    if (res.Ok) ok++; else fail++;
                }
                return "Batch revert finished: " + ok + " mod(s) reverted" + (fail > 0 ? ", " + fail + " failed" : "") + ". Reboot the Switch if any were plugins/overlays.";
            });
        }

        void RunOnline(string tag)
        {
            RunAsync(() =>
            {
                var target = Target();
                if (target == null) return "Could not connect to the Switch.";
                var item = new PushItem
                {
                    Name = row.Component, Category = row.Category ?? "", Installed = row.Installed ?? "",
                    Latest = tag, Repo = row.Repo, Asset = row.Asset ?? "", TargetPath = row.TargetPath ?? "",
                    TagOverride = tag
                };
                string stage = Path.Combine(Path.GetTempPath(), "sua_revert_" + Guid.NewGuid().ToString("N"));
                var res = PushEngine.Run(new List<PushItem> { item }, target, stage, m => { if (log != null) log(m); }, null, false);
                try { Directory.Delete(stage, true); } catch { }
                return res.Ok > 0 ? "Reverted " + row.Component + " to " + tag + "." + (item.NeedsReboot ? " Reboot the Switch to apply." : "")
                    : "Online revert did not complete: " + res.Message;
            });
        }
    }
}
