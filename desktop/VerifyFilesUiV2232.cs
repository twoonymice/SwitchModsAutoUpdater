// v2.2.32: user-facing, read-only Verify files window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static partial class VerifyFilesV2223
    {
        static string LeafV2232(string p)
        {
            p = (p ?? "").Replace('\\', '/').TrimEnd('/');
            return p.Substring(p.LastIndexOf('/') + 1);
        }

        static byte[] ExtractOtherArchiveV2232(byte[] asset, string ext, string installedPath)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_verify_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmp);
                string archive = Path.Combine(tmp, "asset" + ext);
                string dir = Path.Combine(tmp, "files");
                File.WriteAllBytes(archive, asset);
                string error;
                bool fullExtracted = ArchiveExtractV1761.TryExtract(archive, dir, out error);
                string want = (installedPath ?? "").Replace('\\', '/').TrimStart('/');
                string leaf = LeafV2232(want);
                string bare = leaf;
                if (bare.StartsWith("WIFI-UNSAFE-", StringComparison.OrdinalIgnoreCase)) bare = bare.Substring("WIFI-UNSAFE-".Length);
                if (bare.StartsWith("(") && bare.Contains(")")) bare = bare.Replace("(", "").Replace(")", "");
                if (!fullExtracted)
                {
                    if (ArchiveExtractV1761.DetectFormat(archive) != "7z") return null;
                    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                    List<string> listed;
                    string bareName = bare;
                    if (!EmbeddedSharpCompressV1771.TryExtract7zSelectedV2232(archive, dir, all =>
                    {
                        string chosen = null; int chosenRank = 99;
                        foreach (string rel in all)
                        {
                            string name = LeafV2232(rel);
                            int rank = want.Length > 0 && (rel.Equals(want, StringComparison.OrdinalIgnoreCase) || rel.EndsWith("/" + want, StringComparison.OrdinalIgnoreCase)) ? 0
                                : leaf.Length > 0 && name.Equals(leaf, StringComparison.OrdinalIgnoreCase) ? 1
                                : bareName.Length > 0 && name.Equals(bareName, StringComparison.OrdinalIgnoreCase) ? 2 : 99;
                            if (rank < chosenRank) { chosen = rel; chosenRank = rank; }
                        }
                        return rel => chosen != null && rel.Equals(chosen, StringComparison.OrdinalIgnoreCase);
                    }, out listed, out error)) return null;
                }
                string best = null;
                int bestRank = 99;
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(dir.Length).Replace('\\', '/').TrimStart('/');
                    string name = LeafV2232(rel);
                    int rank = 99;
                    if (want.Length > 0 && (rel.Equals(want, StringComparison.OrdinalIgnoreCase) || rel.EndsWith("/" + want, StringComparison.OrdinalIgnoreCase))) rank = 0;
                    else if (leaf.Length > 0 && name.Equals(leaf, StringComparison.OrdinalIgnoreCase)) rank = 1;
                    else if (bare.Length > 0 && name.Equals(bare, StringComparison.OrdinalIgnoreCase)) rank = 2;
                    if (rank < bestRank) { best = f; bestRank = rank; }
                }
                return best == null ? null : File.ReadAllBytes(best);
            }
            catch { return null; }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
        }

        static VerifyFileResultV2223 VerifyDirectV2232(ComponentRow row, ISwitchFs fs, VerifyFileResultV2223 res, string url, string member)
        {
            res.Result = Couldnt;
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https")
            { res.Detail = "No linked GitHub source."; return res; }
            string mapped = SourceLinks.MapListingPageV2231(uri);
            if (mapped != null) { url = mapped; uri = new Uri(mapped); }
            if (SourceLinks.LooksLikeWebPageV2231(uri))
            { res.Detail = "No downloadable official file is linked. Link a GitHub source or a direct download."; return res; }

            string installedPath = ResolveInstalledPath(row, fs);
            byte[] asset = Download(url);
            ThrowIfCancelledV2232();
            if (asset == null || asset.Length == 0) { res.Detail = "Could not download the official asset."; return res; }
            if (SourceLinks.IsHtmlBytesV2232(asset)) { res.Detail = "The linked source returned a web page instead of a file."; return res; }
            string assetName = AssetFileNameV2232(url);
            string ext = Path.GetExtension(assetName).ToLowerInvariant();
            if (ext != ".zip" && ext != ".7z" && ext != ".rar")
            {
                if (asset.Length >= 4 && asset[0] == 0x50 && asset[1] == 0x4b && asset[2] == 3 && asset[3] == 4) assetName += ".zip";
                else if (asset.Length >= 6 && asset[0] == 0x37 && asset[1] == 0x7a && asset[2] == 0xbc && asset[3] == 0xaf) assetName += ".7z";
                else if (asset.Length >= 4 && asset[0] == 0x52 && asset[1] == 0x61 && asset[2] == 0x72 && asset[3] == 0x21) assetName += ".rar";
            }

            var paths = new List<string>();
            if (!string.IsNullOrEmpty(installedPath)) paths.Add(installedPath);
            foreach (var piece in (row.SwitchPath ?? "").Split(','))
            {
                string p = System.Text.RegularExpressions.Regex.Replace(piece.Trim(), @"\s*\(\d+ copies\)\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim().Replace('\\', '/');
                if (p.Length > 0 && !paths.Contains(p)) paths.Add(p);
            }
            bool readAny = false, foundOfficial = false;
            string firstDiff = "";
            foreach (var p in paths)
            {
                ThrowIfCancelledV2232();
                byte[] installed = null;
                if (InstalledHookForTest != null) installed = InstalledHookForTest(row);
                else if (fs != null) { try { installed = fs.ReadBytes(p, 64 * 1024 * 1024); } catch { } }
                if (installed == null || installed.Length == 0) continue;
                readAny = true;
                byte[] official = ExtractMatch(asset, assetName, p);
                if (official == null && member.Length > 0) official = ExtractMatch(asset, assetName, member);
                if (official == null) continue;
                foundOfficial = true;
                if (AssetStatus.Sha256Of(installed) == AssetStatus.Sha256Of(official) && Crc32(installed) == Crc32(official))
                {
                    res.Result = Verified; res.Path = p;
                    res.Detail = "Matches " + uri.Host + " linked file (" + assetName + "), SHA-256 and CRC32 match.";
                    if (firstDiff.Length > 0) res.Detail += " Another copy differs: " + firstDiff + ".";
                    return res;
                }
                if (firstDiff.Length == 0) firstDiff = p;
                if (InstalledHookForTest != null) break;
            }
            if (!readAny) { res.Detail = "Could not read the installed file."; return res; }
            if (!foundOfficial) { res.Detail = "The official archive does not contain the installed file."; return res; }
            res.Result = Differs;
            res.Detail = "Does not match " + uri.Host + " linked file (" + assetName + "), SHA-256 differs.";
            return res;
        }

        public static List<ComponentRow> TargetsV2232(IEnumerable<ComponentRow> rows)
        {
            var list = new List<ComponentRow>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows ?? new ComponentRow[0])
            {
                if (r == null || !IsTarget(r) || r.IsCosmeticMod) continue;
                if (Forbidden(r.SwitchPath, r.Category)) continue;
                if ((r.OnSwitch ?? "").Equals("no", StringComparison.OrdinalIgnoreCase)) continue;
                string path = (r.SwitchPath ?? "").Trim().Replace('\\', '/');
                string key = path.Length > 0 ? path : "name:" + (r.Component ?? "");
                if (seen.Add(key)) list.Add(r);
            }
            return list;
        }

        static int RankV2232(VerifyFileResultV2223 r)
        {
            if (r.Result == Differs) return 0;
            if (r.Result == Couldnt) return 1;
            return 2;
        }

        public static List<VerifyFileResultV2223> SortedV2232(IEnumerable<VerifyFileResultV2223> results)
        {
            return (results ?? new VerifyFileResultV2223[0])
                .OrderBy(r => RankV2232(r))
                .ThenBy(r => r.Name ?? "", StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static string SummaryV2232(IEnumerable<VerifyFileResultV2223> results)
        {
            var l = (results ?? new VerifyFileResultV2223[0]).ToList();
            return l.Count(r => r.Result == Verified) + " Verified   ·   " +
                   l.Count(r => r.Result == Differs) + " Differs from official   ·   " +
                   l.Count(r => r.Result == Couldnt) + " Couldn't verify";
        }

        public static string PlainDetailV2232(VerifyFileResultV2223 r)
        {
            string d = r.Detail ?? "";
            if (d == "No linked GitHub source.") return "This file isn't linked to an official source, so there is nothing to compare it with.";
            if (d == "No official asset matched this file.") return "The official release doesn't list a download for this file.";
            if (d == "Could not download the official asset.") return "The official download couldn't be retrieved. Check your internet connection and try again.";
            if (d == "The official archive does not contain the installed file.") return "The official download doesn't contain a file with this name.";
            if (d == "Could not read the installed file.") return "The installed file couldn't be read. It may have been moved or the connection was lost.";
            if (d.StartsWith("Matches ") || d.StartsWith("Does not match "))
            {
                bool same = r.Result == Verified;
                string src = d.Substring(same ? "Matches ".Length : "Does not match ".Length);
                int cut = src.IndexOf(", SHA-256", StringComparison.Ordinal);
                string extra = "";
                if (cut >= 0)
                {
                    string rest = src.Substring(cut);
                    src = src.Substring(0, cut);
                    int u = rest.IndexOf("Installed version was unknown", StringComparison.Ordinal);
                    if (u >= 0) extra += " The installed version is unknown, so the latest official release was used.";
                    int c = rest.IndexOf("Another copy differs:", StringComparison.Ordinal);
                    if (c >= 0) extra += " " + rest.Substring(c);
                }
                if (same) return "Identical to the official file from " + src + "." + extra;
                return "This file is different from " + src + ". It may be a modified version, a custom build, or another version." + extra;
            }
            return d;
        }

        internal static void RunV2232(List<ComponentRow> rows, ISwitchFs fs, RunContextV2232 ctx, Action<int, int, VerifyFileResultV2223, ComponentRow, string> progress)
        {
            int next = -1, done = 0;
            object gate = new object();
            int workers = Math.Min(rows.Count, fs is FtpFs ? 1 : 3);
            var threads = new List<Thread>();
            ThreadStart work = delegate
            {
                ContextV2232 = ctx;
                try
                {
                    while (!ctx.Cancelled)
                    {
                        int i = Interlocked.Increment(ref next);
                        if (i >= rows.Count) break;
                        var row = rows[i];
                        int before; lock (gate) before = done;
                        if (progress != null) progress(before, rows.Count, null, row, row.Component ?? "");
                        VerifyFileResultV2223 r;
                        try { r = VerifyRow(row, fs); }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex)
                        {
                            if (ctx.Cancelled) break;
                            r = new VerifyFileResultV2223 { Name = row.Component ?? "", Path = row.SwitchPath ?? "", Result = Couldnt, Detail = "This file couldn't be checked: " + ex.Message };
                        }
                        if (ctx.Cancelled) break;
                        int count;
                        lock (gate) { ctx.Partial.Add(r); count = ++done; }
                        if (progress != null) progress(count, rows.Count, r, row, row.Component ?? "");
                    }
                }
                finally { ContextV2232 = null; }
            };
            for (int w = 0; w < workers; w++)
            {
                var t = new Thread(work);
                t.IsBackground = true;
                threads.Add(t);
                t.Start();
            }
            foreach (var t in threads) t.Join();
        }
    }

    public partial class MainWindow
    {
        internal class VerifyWindowV2232 : Window
        {
            static Brush B(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
            static readonly Brush Bg = B(0x14, 0x16, 0x1B), PanelBg = B(0x1D, 0x20, 0x27), Fg = B(0xE6, 0xE8, 0xEE), Muted = B(0x9A, 0xA1, 0xB2);
            public readonly TextBlock Status, Summary;
            public readonly ProgressBar Progress;
            public readonly StackPanel Results;
            public readonly Button CancelButton, CloseButton, AgainButton;
            readonly List<VerifyFileResultV2223> items = new List<VerifyFileResultV2223>();
            public bool IsClosedV2232;

            public VerifyWindowV2232(bool emulator)
            {
                Title = "Verify files" + (emulator ? " — Emulator Mode" : "");
                var wa = SystemParameters.WorkArea;
                MaxWidth = Math.Max(400, wa.Width - 20);
                MaxHeight = Math.Max(300, wa.Height - 20);
                Width = Math.Min(980, MaxWidth);
                Height = Math.Min(600, MaxHeight);
                MinWidth = Math.Min(520, Width);
                MinHeight = Math.Min(340, Height);
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
                Background = Bg; Foreground = Fg;
                ShowInTaskbar = false;

                var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
                var top = new StackPanel();
                top.Children.Add(new TextBlock { Text = "Verify files", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Fg, Margin = new Thickness(0, 0, 0, 6) });
                top.Children.Add(new TextBlock
                {
                    Text = "Compares installed homebrew, sysmodules, overlays and Skyline plugins " + (emulator ? "in your emulator" : "on your Switch") +
                           " with their official downloads. This only reads files; nothing is changed, installed or deleted.",
                    TextWrapping = TextWrapping.Wrap, Foreground = Muted, FontSize = 13, Margin = new Thickness(0, 0, 0, 12)
                });
                Status = new TextBlock { Text = "Connecting to " + (emulator ? "the emulator folder" : "your Switch or SD card") + "…", TextWrapping = TextWrapping.Wrap, Foreground = Fg, FontSize = 13, Margin = new Thickness(0, 0, 0, 6), Tag = "VerifyStatusV2232" };
                top.Children.Add(Status);
                Progress = new ProgressBar { Minimum = 0, Maximum = 100, IsIndeterminate = true, Height = 8, Margin = new Thickness(0, 0, 0, 10), Foreground = B(0x60, 0xA5, 0xFA), Background = PanelBg, BorderThickness = new Thickness(0) };
                top.Children.Add(Progress);
                Summary = new TextBlock { Text = VerifyFilesV2223.SummaryV2232(items), Foreground = Fg, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap, Tag = "VerifySummaryV2232" };
                top.Children.Add(Summary);
                top.Children.Add(MakeRowV2232("Name", "Result", "Details", Muted, true));
                DockPanel.SetDock(top, Dock.Top);
                root.Children.Add(top);

                var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
                AgainButton = MakeBtnV2232("Verify again");
                AgainButton.Visibility = Visibility.Collapsed;
                CancelButton = MakeBtnV2232("Cancel");
                CloseButton = MakeBtnV2232("Close");
                CloseButton.IsCancel = false;
                bottom.Children.Add(AgainButton); bottom.Children.Add(CancelButton); bottom.Children.Add(CloseButton);
                DockPanel.SetDock(bottom, Dock.Bottom);
                root.Children.Add(bottom);

                Results = new StackPanel();
                root.Children.Add(new ScrollViewer { Content = Results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Tag = "VerifyResultsV2232" });
                Content = root;
                CloseButton.Click += delegate { Close(); };
                Closed += delegate { IsClosedV2232 = true; };
                KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
            }

            internal static Button MakeBtnV2232(string text)
            {
                var b = new Button
                {
                    Content = text, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0),
                    Foreground = Fg, Background = B(0x2B, 0x30, 0x3D), BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand, FontWeight = FontWeights.SemiBold
                };
                var bd = new FrameworkElementFactory(typeof(Border));
                bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
                bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
                bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
                var cp = new FrameworkElementFactory(typeof(ContentPresenter));
                cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                bd.AppendChild(cp);
                var t = new ControlTemplate(typeof(Button)) { VisualTree = bd };
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Control.BackgroundProperty, B(0x3A, 0x45, 0x5C)));
                t.Triggers.Add(hover);
                var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
                disabled.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
                t.Triggers.Add(disabled);
                b.Template = t;
                return b;
            }

            static FrameworkElement MakeRowV2232(string name, string result, string detail, Brush color, bool header)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) });
                var n = new TextBlock { Text = name, Foreground = Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0), FontWeight = header ? FontWeights.SemiBold : FontWeights.Normal };
                var r = new TextBlock { Text = result, Foreground = color, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0), FontWeight = FontWeights.SemiBold };
                var d = new TextBlock { Text = detail, Foreground = header ? Fg : Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0), FontWeight = header ? FontWeights.SemiBold : FontWeights.Normal };
                Grid.SetColumn(r, 1); Grid.SetColumn(d, 2);
                g.Children.Add(n); g.Children.Add(r); g.Children.Add(d);
                return new Border { Child = g, Background = header ? Brushes.Transparent : PanelBg, CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 6, 6, 6), Margin = new Thickness(0, 0, 0, 4) };
            }

            public void AddResult(VerifyFileResultV2223 r)
            {
                items.Add(r);
                Summary.Text = VerifyFilesV2223.SummaryV2232(items);
                RenderPending();
            }

            bool renderQueued;
            void RenderPending()
            {
                if (renderQueued) return;
                renderQueued = true;
                Dispatcher.BeginInvoke(DispatcherPrioritySafe(), new Action(() => { renderQueued = false; if (!IsClosedV2232) RenderAll(); }));
            }
            static System.Windows.Threading.DispatcherPriority DispatcherPrioritySafe() { return System.Windows.Threading.DispatcherPriority.Background; }

            public void SetResults(IEnumerable<VerifyFileResultV2223> results)
            {
                items.Clear();
                if (results != null) items.AddRange(results);
                Summary.Text = VerifyFilesV2223.SummaryV2232(items);
                RenderAll();
            }

            void RenderAll()
            {
                Results.Children.Clear();
                foreach (var r in VerifyFilesV2223.SortedV2232(items))
                {
                    Brush c = r.Result == VerifyFilesV2223.Verified ? B(0x3D, 0xD6, 0x8C) :
                              r.Result == VerifyFilesV2223.Differs ? B(0xFF, 0xB8, 0x4D) : B(0xCB, 0xD5, 0xE1);
                    var el = MakeRowV2232(r.Name, r.Result, VerifyFilesV2223.PlainDetailV2232(r), c, false);
                    el.ToolTip = r.Path;
                    System.Windows.Automation.AutomationProperties.SetName(el, r.Name + " — " + r.Result);
                    Results.Children.Add(el);
                }
            }

            internal void ShowProgress(int done, int total, string current)
            {
                Progress.IsIndeterminate = false;
                Progress.Maximum = Math.Max(1, total);
                Progress.Value = done;
                Status.Text = "Checking " + Math.Min(total, done + (done < total ? 1 : 0)) + " of " + total +
                              (string.IsNullOrEmpty(current) ? "…" : " — " + current) + " (" + done + " completed)";
            }

            internal void Finish(VerifyRunV2232 run)
            {
                SetResults(run.Results);
                Progress.IsIndeterminate = false;
                if (run.Cancelled)
                    Status.Text = "Verification cancelled. " + run.Results.Count + " of " + run.Total + " file(s) were checked; nothing was changed.";
                else if (run.Error.Length > 0)
                    Status.Text = "Verification couldn't finish: " + run.Error + " Nothing was changed. Close this window or choose Verify again to retry.";
                else if (run.Message.Length > 0)
                    Status.Text = run.Message;
                else
                    Status.Text = "Verification complete. " + run.Results.Count + " file(s) checked. Nothing was changed.";
                if (!run.Cancelled && run.Error.Length == 0 && run.Message.Length == 0)
                { Progress.Maximum = Math.Max(1, run.Total); Progress.Value = Progress.Maximum; }
                Progress.Visibility = run.Message.Length > 0 && run.Results.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                CancelButton.IsEnabled = false;
                CancelButton.Visibility = Visibility.Collapsed;
                AgainButton.Visibility = Visibility.Visible;
            }
        }

        internal class VerifyRunV2232
        {
            public VerifyFilesV2223.RunContextV2232 Ctx = new VerifyFilesV2223.RunContextV2232();
            public List<VerifyFileResultV2223> Results = new List<VerifyFileResultV2223>();
            public List<KeyValuePair<ComponentRow, VerifyFileResultV2223>> Pairs = new List<KeyValuePair<ComponentRow, VerifyFileResultV2223>>();
            public bool Automatic, Finished, Cancelled;
            public int Total, Done;
            public string Error = "", Message = "", Current = "", StatusText = "";
            public VerifyWindowV2232 Window;
        }

        VerifyRunV2232 verifyRunV2232;
        internal Func<ISwitchFs> VerifySourceHookForTestV2232;
        Panel verifyRootBarV2232;
        bool pinningVerifyV2232;
        Border verifyNoticeV2232;
        TextBlock verifyNoticeTextV2232;

        internal void KeepVerifyFilesLastV2232()
        {
            if (pinningVerifyV2232 || verifyFilesBtnV2223 == null || verifyRootBarV2232 == null) return;
            Panel root = verifyRootBarV2232;
            if (utilitiesExpandedV214 != null)
            {
                var current = utilitiesExpandedV214.Children.OfType<WrapPanel>().FirstOrDefault();
                if (current != null) root = current;
            }
            int n = root.Children.Count;
            if (n > 0 && Object.ReferenceEquals(root.Children[n - 1], verifyFilesBtnV2223)) return;
            try
            {
                pinningVerifyV2232 = true;
                DependencyObject parent = LogicalTreeHelper.GetParent(verifyFilesBtnV2223) ?? VisualTreeHelper.GetParent(verifyFilesBtnV2223);
                if (parent is Panel) ((Panel)parent).Children.Remove(verifyFilesBtnV2223);
                else if (parent is Decorator && ((Decorator)parent).Child == verifyFilesBtnV2223) ((Decorator)parent).Child = null;
                else if (parent is ContentControl && ((ContentControl)parent).Content == verifyFilesBtnV2223) ((ContentControl)parent).Content = null;
                root.Children.Add(verifyFilesBtnV2223);
            }
            finally { pinningVerifyV2232 = false; }
        }

        internal void AttachVerifyFilesOrderV2232(Panel bar)
        {
            verifyRootBarV2232 = bar;
            bar.LayoutUpdated += delegate { try { KeepVerifyFilesLastV2232(); } catch { } };
            KeepVerifyFilesLastV2232();
        }

        void UiVerifyV2232(Action a)
        {
            try
            {
                if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                Dispatcher.BeginInvoke(new Action(() => { try { a(); } catch { } }));
            }
            catch { }
        }

        VerifyWindowV2232 CreateVerifyWindowV2232(VerifyRunV2232 run)
        {
            var w = new VerifyWindowV2232(EmulatorModeV200.On);
            if (IsVisible) w.Owner = this;
            else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            run.Window = w;
            w.CancelButton.Click += delegate { CancelVerifyV2232(run); };
            w.Closing += delegate
            {
                if (run.Finished) return;
                if (!run.Automatic) CancelVerifyV2232(run);
                else UiVerifyV2232(() =>
                {
                    if (verifyRunV2232 == run && !run.Finished)
                        ShowVerifyNoticeV2232(run, "Automatic file verification is running in the background…");
                });
            };
            w.AgainButton.Click += delegate
            {
                if (verifyRunV2232 != null && !verifyRunV2232.Finished)
                {
                    w.Status.Text = "The previous verification is still stopping. Try again in a moment.";
                    return;
                }
                w.Close();
                StartVerifyFilesV2223(false);
            };
            return w;
        }

        void CancelVerifyV2232(VerifyRunV2232 run)
        {
            if (run == null || run.Finished) return;
            try { run.Ctx.Cts.Cancel(); } catch { }
            if (run.Window != null && !run.Window.IsClosedV2232)
            {
                run.Window.Status.Text = "Cancelling… waiting for the current file to stop.";
                run.Window.CancelButton.IsEnabled = false;
            }
        }

        void ShowVerifyWindowV2232(VerifyRunV2232 run)
        {
            var w = run.Window;
            if (w == null || w.IsClosedV2232)
            {
                w = CreateVerifyWindowV2232(run);
                if (run.Finished) w.Finish(run);
                else
                {
                    w.SetResults(run.Results);
                    if (run.Total > 0) w.ShowProgress(run.Done, run.Total, run.Current);
                    else if (run.StatusText.Length > 0) w.Status.Text = run.StatusText;
                    if (run.Ctx.Cancelled) { w.CancelButton.IsEnabled = false; w.Status.Text = "Cancelling…"; }
                }
            }
            if (!w.IsVisible) w.Show();
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
            if (verifyNoticeV2232 != null) verifyNoticeV2232.Visibility = Visibility.Collapsed;
        }

        void ShowVerifyNoticeV2232(VerifyRunV2232 run, string text)
        {
            if (run.Window != null && !run.Window.IsClosedV2232 && run.Window.IsVisible) return;
            if (verifyNoticeV2232 == null)
            {
                StackPanel host = utilitiesShellV214 != null ? utilitiesShellV214.Child as StackPanel : null;
                if (host == null) return;
                var dp = new DockPanel();
                var dismiss = VerifyWindowV2232.MakeBtnV2232("Dismiss");
                dismiss.Padding = new Thickness(10, 2, 10, 2);
                dismiss.Click += delegate { verifyNoticeV2232.Visibility = Visibility.Collapsed; };
                DockPanel.SetDock(dismiss, Dock.Right);
                dp.Children.Add(dismiss);
                var open = VerifyWindowV2232.MakeBtnV2232("View results");
                open.Padding = new Thickness(10, 2, 10, 2);
                open.Tag = "VerifyNoticeOpenV2232";
                open.Click += delegate { if (verifyRunV2232 != null) ShowVerifyWindowV2232(verifyRunV2232); };
                DockPanel.SetDock(open, Dock.Right);
                dp.Children.Add(open);
                verifyNoticeTextV2232 = new TextBlock { Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                dp.Children.Add(verifyNoticeTextV2232);
                verifyNoticeV2232 = new Border
                {
                    Child = dp, Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x20, 0x27)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x45, 0x5C)), BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 4, 6, 4), Margin = new Thickness(0, 2, 0, 3),
                    Tag = "VerifyNoticeV2232"
                };
                host.Children.Add(verifyNoticeV2232);
            }
            verifyNoticeTextV2232.Text = text;
            verifyNoticeV2232.Visibility = Visibility.Visible;
        }

        bool VerifyListsLoadingV2232()
        {
            if (!BgAllowedV165 || isSwitchDisconnectedV152) return false;
            if (scanLoading) return true;
            if (bgRunningV165 && !PageScannedV165(bgPageV165)) return true;
            if (bgPendingV165 || bgWaitingForActiveV165)
            {
                if (!PageScannedV165(OtherPageV165(activePage))) return true;
            }
            return false;
        }

        void StartVerifyFilesV2223(bool automatic)
        {
            if (verifyRunV2232 != null && !verifyRunV2232.Finished)
            {
                if (!automatic) ShowVerifyWindowV2232(verifyRunV2232);
                return;
            }
            if (!automatic && verifyRunV2232 != null && verifyRunV2232.Window != null &&
                !verifyRunV2232.Window.IsClosedV2232 && verifyRunV2232.Window.IsVisible)
            {
                // The previous results are still open: start a fresh check in one window.
                verifyRunV2232.Window.Close();
            }

            var run = new VerifyRunV2232 { Automatic = automatic };
            verifyRunV2232 = run;
            AppendLog((automatic ? "Verify files after Check for Updates" : "Verify files") + ": read-only comparison with official GitHub release assets.");

            string mode = scanModeOverride;
            bool emulator = EmulatorModeV200.On;
            if (!automatic) ShowVerifyWindowV2232(run);
            else ShowVerifyNoticeV2232(run, "Automatic file verification is running in the background…");

            List<ComponentRow> rows;
            try { rows = VerifyFilesV2223.TargetsV2232(switchRows.Concat(smashRows).Concat(allRows)); }
            catch (Exception ex)
            {
                run.Error = ex.Message;
                CompleteVerifyV2232(run);
                return;
            }
            run.Total = rows.Count;
            var hook = VerifySourceHookForTestV2232;
            bool startedDuringLoading = hook == null && VerifyListsLoadingV2232();
            var thread = new Thread(delegate()
            {
                try
                {
                    ISwitchFs fs;
                    var openLog = new List<string>();
                    if (hook != null) fs = hook();
                    else
                    {
                        string kind;
                        fs = SwitchScanner.OpenSource(AppSettings.Load(), mode, openLog, out kind);
                    }
                    if (run.Ctx.Cancelled) { }
                    else if (fs == null)
                    {
                        run.Message = emulator
                            ? "No emulator folder is available. Choose an existing emulator folder in Emulator Mode, then verify again."
                            : "No Switch or SD card is connected. Connect your Switch or insert its SD card, then choose Verify again.";
                    }
                    else if (rows.Count == 0 && !startedDuringLoading)
                    {
                        run.Message = "There are no files to verify. Scan your " + (emulator ? "emulator" : "Switch or SD card") +
                                      " first, and link homebrew, sysmodules, overlays or Skyline plugins to an official source.";
                    }
                    else
                    {
                        Action<int, int, VerifyFileResultV2223, ComponentRow, string> onProgress = (done, total, result, row, name) =>
                        {
                            UiVerifyV2232(() =>
                            {
                                if (result != null)
                                {
                                    run.Results.Add(result);
                                    run.Pairs.Add(new KeyValuePair<ComponentRow, VerifyFileResultV2223>(row, result));
                                    run.Done = run.Results.Count;
                                }
                                run.Current = name ?? "";
                                var w = run.Window;
                                if (w != null && !w.IsClosedV2232)
                                {
                                    if (result != null) w.AddResult(result);
                                    if (!run.Ctx.Cancelled) w.ShowProgress(run.Done, Math.Max(total, run.Total), run.Current);
                                }
                            });

                        };
                        if (rows.Count > 0) VerifyFilesV2223.RunV2232(rows, fs, run.Ctx, onProgress);
                        // Include files that appear while the app is still loading at startup.
                        if (startedDuringLoading)
                        {
                            Func<ComponentRow, string> keyOf = delegate(ComponentRow row)
                            {
                                string path = (row.SwitchPath ?? "").Trim().Replace('\\', '/');
                                return path.Length > 0 ? path : "name:" + (row.Component ?? "");
                            };
                            var known = new HashSet<string>(rows.Select(keyOf), StringComparer.OrdinalIgnoreCase);
                            DateTime waitSince = DateTime.UtcNow;
                            while (!run.Ctx.Cancelled && !Dispatcher.HasShutdownStarted)
                            {
                                var added = new List<ComponentRow>();
                                bool loading = false, changed = false;
                                Dispatcher.Invoke(new Action(delegate
                                {
                                    changed = EmulatorModeV200.On != emulator || scanModeOverride != mode;
                                    if (changed) return;
                                    loading = VerifyListsLoadingV2232();
                                    foreach (var candidate in VerifyFilesV2223.TargetsV2232(switchRows.Concat(smashRows).Concat(allRows)))
                                        if (known.Add(keyOf(candidate))) added.Add(candidate);
                                    run.Total += added.Count;
                                    if (added.Count == 0 && loading)
                                    {
                                        run.StatusText = "Checked " + run.Done + " file(s). Waiting for the remaining file lists to finish loading…";
                                        if (run.Window != null && !run.Window.IsClosedV2232 && !run.Ctx.Cancelled)
                                            run.Window.Status.Text = run.StatusText;
                                    }
                                }));
                                if (changed)
                                {
                                    run.Message = "The connected source changed during verification. These results may be incomplete; choose Verify again.";
                                    break;
                                }
                                if (added.Count > 0)
                                {
                                    VerifyFilesV2223.RunV2232(added, fs, run.Ctx, onProgress);
                                    waitSince = DateTime.UtcNow;
                                    continue;
                                }
                                if (!loading) break;
                                if ((DateTime.UtcNow - waitSince).TotalMinutes >= 3)
                                {
                                    run.Message = "The file lists are still loading, so these results may be incomplete. Choose Verify again after loading finishes.";
                                    break;
                                }
                                Thread.Sleep(300);
                            }
                            if (!run.Ctx.Cancelled && run.Total == 0 && run.Message.Length == 0)
                                run.Message = "There are no files to verify. Scan your " + (emulator ? "emulator" : "Switch or SD card") +
                                              " first, and link homebrew, sysmodules, overlays or Skyline plugins to an official source.";
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { if (!run.Ctx.Cancelled) run.Error = ex.Message; }
                UiVerifyV2232(() => CompleteVerifyV2232(run));
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void CompleteVerifyV2232(VerifyRunV2232 run)
        {
            if (run.Finished) return;
            run.Cancelled = run.Ctx.Cancelled;
            run.Finished = true;
            try
            {
                if (run.Error.Length > 0) AppendLog("Verify files failed: " + run.Error);
                foreach (var kv in run.Pairs)
                {
                    var row = kv.Key; var r = kv.Value;
                    string note = r.Result + (r.Detail.Length > 0 ? " — " + r.Detail : "");
                    if ((row.Compat ?? "").IndexOf("Verified", StringComparison.Ordinal) < 0 && (row.Compat ?? "").IndexOf("Differs from official", StringComparison.Ordinal) < 0 && (row.Compat ?? "").IndexOf("Couldn't verify", StringComparison.Ordinal) < 0)
                        row.Compat = ((row.Compat ?? "").Length > 0 ? row.Compat + " · " : "") + note;
                    AppendLog("Verify files | " + r.Name + " | " + r.Result + " | " + r.Detail);
                }
                AppendLog("Verify files: " + run.Results.Count + " item(s)" + (run.Cancelled ? " (cancelled)" : "") + ". Nothing was written to the Switch.");
                if (run.Window != null && !run.Window.IsClosedV2232) run.Window.Finish(run);
                if (run.Automatic && !run.Cancelled)
                {
                    string summary = run.Error.Length > 0 ? "Verification couldn't finish: " + run.Error :
                                     run.Message.Length > 0 ? run.Message : VerifyFilesV2223.SummaryV2232(run.Results);
                    ShowVerifyNoticeV2232(run, "Automatic file verification finished — " + summary);
                }
                else if (run.Automatic && verifyNoticeV2232 != null && (run.Window == null || run.Window.IsClosedV2232 || !run.Window.IsVisible))
                {
                    verifyNoticeV2232.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                try
                {
                    AppendLog("Verify files display failed: " + ex.Message);
                    if (run.Window != null && !run.Window.IsClosedV2232) run.Window.Status.Text = "Couldn't display the verification results: " + ex.Message;
                }
                catch { }
            }
        }

        internal void StartVerifyForTestV2232(bool automatic) { StartVerifyFilesV2223(automatic); }
        internal VerifyRunV2232 VerifyRunForTestV2232 { get { return verifyRunV2232; } }
        internal Button VerifyButtonForTestV2232 { get { return verifyFilesBtnV2223; } }
        internal Border VerifyNoticeForTestV2232 { get { return verifyNoticeV2232; } }
        internal void ReorderUtilitiesForTestV2232() { ReorderToolbarGroupsV214(toolbarBarV1424); }
    }
}
