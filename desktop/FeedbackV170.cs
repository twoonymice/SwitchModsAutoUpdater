// v1.7.0: "Help ▾" toolbar dropdown (replaces the "Tools ▾" label) + Feedback dialog.
// Help menu: Crash Logs, Power user diagnostics, Troubleshoot, Feedback, then the remaining tools kept under "More Tools ▸".
// Feedback: Bug Report / Feature Suggestion -> aggregated locally in feedback_submissions.json (next to ui_prefs.json),
// sent to Eric via a pre-filled GitHub new-issue URL (labels bug / enhancement), or directly through the GitHub Issues API
// only when the user already configured GITHUB_TOKEN / ui_prefs.json "github_token". No credentials are required, stored or logged.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class FeedbackEntryV170
    {
        public string Id = "";
        public string CreatedUtc = "";
        public string Category = "bug";          // "bug" | "enhancement"
        public string Title = "";
        public string Description = "";
        public bool IncludeEnvironment;
        public string Environment = "";
        public string SendStatus = "saved";      // saved | opened_github_url | submitted_api | api_failed_opened_url
        public string IssueUrl = "";

        public string CategoryLabel { get { return Category == "enhancement" ? "Feature Suggestion" : "Bug Report"; } }
    }

    public static class FeedbackStoreV170
    {
        public const string RepoOwner = "twoonymice";
        public const string RepoName = "SwitchModsAutoUpdater";
        public const string FileName = "feedback_submissions.json";
        public static string OverridePathForTest = null;
        public static Func<string> TokenProviderForTest = null;        // tests: supply / suppress token without touching real config
        public static Func<string, string, string> ApiPostHookForTest = null;   // tests: (jsonBody, token) -> created issue html_url
        public static Action<string> OpenUrlHookForTest = null;        // tests: capture opened URL instead of launching the browser
        public static bool DisableClipboardForTest = false;
        public static int MaxUrlLength = 7000;

        public static string StorePath()
        {
            if (!string.IsNullOrEmpty(OverridePathForTest)) return OverridePathForTest;
            string prefs = UiPrefsV166.OverridePathForTest;
            if (!string.IsNullOrEmpty(prefs)) return Path.Combine(Path.GetDirectoryName(prefs) ?? ".", FileName);
            return Path.Combine(Program.BaseDir ?? ".", FileName);
        }

        static JavaScriptSerializer Ser() { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }; }

        public static List<FeedbackEntryV170> Load()
        {
            var list = new List<FeedbackEntryV170>();
            try
            {
                string p = StorePath();
                if (!File.Exists(p)) return list;
                var arr = Ser().DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as object[];
                if (arr == null) return list;
                foreach (var o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var e = new FeedbackEntryV170();
                    e.Id = S(d, "id"); e.CreatedUtc = S(d, "created_utc"); e.Category = NormalizeCategory(S(d, "category"));
                    e.Title = S(d, "title"); e.Description = S(d, "description");
                    object inc; e.IncludeEnvironment = d.TryGetValue("include_environment", out inc) && inc is bool && (bool)inc;
                    e.Environment = S(d, "environment"); e.SendStatus = S(d, "send_status"); e.IssueUrl = S(d, "issue_url");
                    list.Add(e);
                }
            }
            catch { }
            return list;
        }

        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }

        public static void SaveAll(List<FeedbackEntryV170> list)
        {
            var arr = new List<Dictionary<string, object>>();
            foreach (var e in list ?? new List<FeedbackEntryV170>())
            {
                var d = new Dictionary<string, object>();
                d["id"] = e.Id; d["created_utc"] = e.CreatedUtc; d["category"] = e.Category; d["title"] = e.Title;
                d["description"] = e.Description; d["include_environment"] = e.IncludeEnvironment; d["environment"] = e.Environment;
                d["send_status"] = e.SendStatus; d["issue_url"] = e.IssueUrl;
                arr.Add(d);
            }
            string p = StorePath();
            string dir = Path.GetDirectoryName(p);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = p + ".tmp";
            File.WriteAllText(tmp, Ser().Serialize(arr), new UTF8Encoding(false));
            if (File.Exists(p)) File.Delete(p);
            File.Move(tmp, p);
        }

        public static void Append(FeedbackEntryV170 e)
        {
            var list = Load();
            list.Add(e);
            SaveAll(list);
        }

        public static void Update(FeedbackEntryV170 e)
        {
            var list = Load();
            for (int i = 0; i < list.Count; i++) if (list[i].Id == e.Id) list[i] = e;
            SaveAll(list);
        }

        public static string NormalizeCategory(string c)
        {
            c = (c ?? "").Trim().ToLowerInvariant();
            return c.StartsWith("feature") || c.StartsWith("enhance") || c.StartsWith("suggestion") ? "enhancement" : "bug";
        }

        public static string Validate(string title, string description)
        {
            if (string.IsNullOrWhiteSpace(title)) return "Please enter a short title.";
            if ((title ?? "").Trim().Length < 3) return "The title is too short (at least 3 characters).";
            if (string.IsNullOrWhiteSpace(description)) return "Please describe the bug or suggestion.";
            if ((description ?? "").Trim().Length < 10) return "The description is too short (at least 10 characters).";
            return "";
        }

        // Removes anything that looks like a credential, token, or personal path before it leaves the app.
        public static string Redact(string text)
        {
            string t = text ?? "";
            t = Regex.Replace(t, @"(?i)\b(gh[pousr]_[A-Za-z0-9]{10,}|github_pat_[A-Za-z0-9_]{10,})\b", "[redacted token]");
            t = Regex.Replace(t, @"(?i)\b(password|passwd|pass|token|secret|api[_-]?key|authorization)\b(\s*[:=]\s*|\s+)\S+", "$1=[redacted]");
            t = Regex.Replace(t, @"(?i)\b[A-Z]:\\Users\\[^\\\s\""']+", "%USERPROFILE%");
            t = Regex.Replace(t, @"(?i)(/home/|/Users/)[^/\s\""']+", "$1<user>");
            try
            {
                string user = Environment.UserName ?? "";
                if (user.Length >= 3) t = Regex.Replace(t, Regex.Escape(user), "<user>", RegexOptions.IgnoreCase);
            }
            catch { }
            return t;
        }

        // Non-sensitive environment summary: app version, Windows/.NET versions, process bitness. No paths, names or credentials.
        public static string EnvironmentSummary()
        {
            var sb = new StringBuilder();
            sb.AppendLine("- App version: " + RemoteSources.AppVersion);
            try { sb.AppendLine("- Windows: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (64-bit OS)" : " (32-bit OS)")); } catch { }
            try { sb.AppendLine("- .NET CLR: " + Environment.Version); } catch { }
            try { sb.AppendLine("- Process: " + (Environment.Is64BitProcess ? "64-bit" : "32-bit")); } catch { }
            return sb.ToString().TrimEnd();
        }

        public static string IssueTitle(FeedbackEntryV170 e)
        {
            return (e.Category == "enhancement" ? "[Feature] " : "[Bug] ") + Redact(e.Title ?? "").Trim();
        }

        public static string IssueBody(FeedbackEntryV170 e)
        {
            var sb = new StringBuilder();
            sb.AppendLine("**Category:** " + e.CategoryLabel);
            sb.AppendLine();
            sb.AppendLine(Redact(e.Description ?? "").Trim());
            if (e.IncludeEnvironment && !string.IsNullOrWhiteSpace(e.Environment))
            {
                sb.AppendLine();
                sb.AppendLine("**Environment**");
                sb.AppendLine(Redact(e.Environment).Trim());
            }
            sb.AppendLine();
            sb.AppendLine("_Submitted from Switch Mods Auto-Updater " + RemoteSources.AppVersion + " Feedback._");
            return sb.ToString().Replace("\r\n", "\n");
        }

        public static string NewIssueUrl(FeedbackEntryV170 e)
        {
            string baseUrl = "https://github.com/" + RepoOwner + "/" + RepoName + "/issues/new";
            string title = IssueTitle(e);
            string body = IssueBody(e);
            string url = baseUrl + "?labels=" + Uri.EscapeDataString(e.Category) + "&title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body);
            if (url.Length > MaxUrlLength)
            {
                // Very long descriptions: keep the URL within browser limits; the full text is copied to the clipboard.
                string note = "\n\n_(Description shortened for the link — paste the full feedback copied to your clipboard.)_";
                int keep = Math.Max(200, body.Length - (url.Length - MaxUrlLength) - 200);
                while (keep > 100)
                {
                    string shortBody = body.Substring(0, Math.Min(keep, body.Length)) + note;
                    url = baseUrl + "?labels=" + Uri.EscapeDataString(e.Category) + "&title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(shortBody);
                    if (url.Length <= MaxUrlLength) break;
                    keep -= 200;
                }
            }
            return url;
        }

        // Optional token the user configured themselves (never required, never written or logged by this class).
        public static string ConfiguredToken()
        {
            if (TokenProviderForTest != null) return TokenProviderForTest() ?? "";
            try
            {
                string t = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
                if (!string.IsNullOrWhiteSpace(t)) return t.Trim();
            }
            catch { }
            try
            {
                string dir = Path.GetDirectoryName(StorePath()) ?? ".";
                string p = Path.Combine(dir, "ui_prefs.json");
                if (File.Exists(p))
                {
                    var d = Ser().DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                    object v;
                    if (d != null && d.TryGetValue("github_token", out v) && v != null && v.ToString().Trim().Length > 0) return v.ToString().Trim();
                }
            }
            catch { }
            return "";
        }

        public static bool OpenUrl(string url)
        {
            try
            {
                if (OpenUrlHookForTest != null) { OpenUrlHookForTest(url); return true; }
                if (Program.SelfTestRunV1422) return true;   // never launch a browser from self-tests
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }

        public static bool CopyToClipboard(string text)
        {
            if (DisableClipboardForTest || Program.SelfTestRunV1422) return false;
            try { Clipboard.SetText(text ?? ""); return true; } catch { return false; }
        }

        // Direct GitHub Issues API submission (only used when a token is configured). Returns the created issue URL or "".
        public static string PostIssueApi(FeedbackEntryV170 e, string token)
        {
            var d = new Dictionary<string, object>();
            d["title"] = IssueTitle(e);
            d["body"] = IssueBody(e);
            d["labels"] = new string[] { e.Category };
            string json = Ser().Serialize(d);
            if (ApiPostHookForTest != null) return ApiPostHookForTest(json, token) ?? "";
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/issues");
            req.Method = "POST";
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.Accept = "application/vnd.github+json";
            req.Headers["Authorization"] = "Bearer " + token;
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = 20000;
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            req.ContentLength = bytes.Length;
            using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                var o = Ser().DeserializeObject(r.ReadToEnd()) as Dictionary<string, object>;
                object u;
                return o != null && o.TryGetValue("html_url", out u) && u != null ? u.ToString() : "";
            }
        }

        public static string AggregatedSummary()
        {
            var list = Load();
            var sb = new StringBuilder();
            sb.AppendLine("Switch Mods Auto-Updater feedback (" + list.Count + " submission(s))");
            int n = 0;
            foreach (var e in list)
            {
                n++;
                sb.AppendLine();
                sb.AppendLine(n + ". [" + e.CategoryLabel + "] " + Redact(e.Title) + "  (" + e.CreatedUtc + ", " + e.SendStatus + ")");
                sb.AppendLine("   " + Redact(e.Description).Replace("\n", "\n   "));
                if (!string.IsNullOrEmpty(e.IssueUrl)) sb.AppendLine("   Issue: " + e.IssueUrl);
            }
            return sb.ToString();
        }
    }

    public sealed class FeedbackDialogV170 : Window
    {
        public static FeedbackDialogV170 LastOpenedForTest = null;
        public ComboBox CategoryBox, PreviousBox;
        public TextBox TitleBox, DescriptionBox;
        public CheckBox IncludeEnvCheck;
        public TextBlock StatusText;
        public Button SubmitButton, SaveButton, ExportButton, CopyAllButton, DiagnosticsButton;
        public FeedbackEntryV170 LastEntryForTest = null;
        public string LastIssueUrlForTest = "";
        public Task SubmitTaskForTest = null;

        static Brush B(byte r, byte g, byte b) { var br = new SolidColorBrush(Color.FromRgb(r, g, b)); br.Freeze(); return br; }

        public FeedbackDialogV170(Window owner)
        {
            Title = "Feedback — Bug Report or Feature Suggestion";
            Width = 680; Height = 600; MinWidth = 560; MinHeight = 480;
            Background = B(0x10, 0x15, 0x22);
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Segoe UI");
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            try { UiThemeV1423.ApplyToWindow(this); } catch { }

            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
            var head = new TextBlock { Text = "Send feedback to Eric", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            var intro = new TextBlock
            {
                Text = "Report a bug or suggest a feature. Submissions are saved locally in feedback_submissions.json and sent through a pre-filled GitHub issue on twoonymice/SwitchModsAutoUpdater. No passwords, tokens or personal paths are included.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = B(0x9A, 0xA6, 0xBC), Margin = new Thickness(0, 4, 0, 12)
            };
            DockPanel.SetDock(intro, Dock.Top); root.Children.Add(intro);

            StatusText = new TextBlock { Text = "", FontSize = 12, Foreground = B(0xA8, 0xC5, 0xFF), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(StatusText, Dock.Bottom); root.Children.Add(StatusText);

            var btns = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            SubmitButton = MakeBtn("Submit to GitHub", true);
            SaveButton = MakeBtn("Save Locally Only", false);
            CopyAllButton = MakeBtn("Copy All Feedback", false);
            ExportButton = MakeBtn("Export Summary…", false);
            DiagnosticsButton = MakeBtn("Export Diagnostics Bundle…", false);
            DiagnosticsButton.ToolTip = "Save a sanitized .zip with app version, OS/.NET info, and scrubbed logs/settings (no passwords, tokens, IPs, or usernames).";
            var closeBtn = MakeBtn("Close", false);
            btns.Children.Add(SubmitButton); btns.Children.Add(SaveButton); btns.Children.Add(CopyAllButton); btns.Children.Add(ExportButton); btns.Children.Add(DiagnosticsButton); btns.Children.Add(closeBtn);
            DockPanel.SetDock(btns, Dock.Bottom); root.Children.Add(btns);

            var form = new DockPanel { LastChildFill = true };
            var topForm = new StackPanel();
            topForm.Children.Add(Label("Category"));
            CategoryBox = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
            CategoryBox.Items.Add("Bug Report");
            CategoryBox.Items.Add("Feature Suggestion");
            CategoryBox.SelectedIndex = 0;
            topForm.Children.Add(CategoryBox);
            topForm.Children.Add(Label("Title"));
            TitleBox = Input(false);
            topForm.Children.Add(TitleBox);
            topForm.Children.Add(Label("Description"));
            DockPanel.SetDock(topForm, Dock.Top); form.Children.Add(topForm);

            var bottomForm = new StackPanel();
            IncludeEnvCheck = new CheckBox
            {
                Content = "Include non-sensitive app version / environment summary (no paths, names or credentials)",
                IsChecked = true, Foreground = B(0xD0, 0xDA, 0xE8), Margin = new Thickness(0, 8, 0, 6)
            };
            bottomForm.Children.Add(IncludeEnvCheck);
            bottomForm.Children.Add(Label("Previously submitted feedback"));
            PreviousBox = new ComboBox { Margin = new Thickness(0, 0, 0, 0) };
            bottomForm.Children.Add(PreviousBox);
            DockPanel.SetDock(bottomForm, Dock.Bottom); form.Children.Add(bottomForm);

            DescriptionBox = Input(true);
            form.Children.Add(DescriptionBox);
            root.Children.Add(form);
            Content = root;

            SubmitButton.Click += (s, e) => Submit(true);
            SaveButton.Click += (s, e) => Submit(false);
            closeBtn.Click += (s, e) => Close();
            CopyAllButton.Click += (s, e) =>
            {
                string sum = FeedbackStoreV170.AggregatedSummary();
                bool ok = FeedbackStoreV170.CopyToClipboard(sum);
                StatusText.Text = (ok ? "Copied " : "Prepared ") + FeedbackStoreV170.Load().Count + " feedback submission(s).";
            };
            ExportButton.Click += (s, e) => ExportSummary();
            DiagnosticsButton.Click += (s, e) => ExportDiagnosticsBundleV180();
            RefreshPrevious();
        }

        public string Category { get { return CategoryBox.SelectedIndex == 1 ? "enhancement" : "bug"; } }

        // Validates, saves locally (aggregated), then optionally sends to GitHub.
        public FeedbackEntryV170 Submit(bool send)
        {
            string err = FeedbackStoreV170.Validate(TitleBox.Text, DescriptionBox.Text);
            if (err.Length > 0) { StatusText.Text = err; StatusText.Foreground = B(0xFF, 0x9B, 0x9B); return null; }
            StatusText.Foreground = B(0xA8, 0xC5, 0xFF);
            var entry = new FeedbackEntryV170
            {
                Id = Guid.NewGuid().ToString("N"),
                CreatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                Category = Category,
                Title = FeedbackStoreV170.Redact((TitleBox.Text ?? "").Trim()),
                Description = FeedbackStoreV170.Redact((DescriptionBox.Text ?? "").Trim()),
                IncludeEnvironment = IncludeEnvCheck.IsChecked == true,
                SendStatus = "saved"
            };
            if (entry.IncludeEnvironment) entry.Environment = FeedbackStoreV170.EnvironmentSummary();
            try { FeedbackStoreV170.Append(entry); }
            catch (Exception ex) { StatusText.Text = "Could not save feedback locally: " + ex.Message; return null; }
            LastEntryForTest = entry;
            RefreshPrevious();
            if (!send) { StatusText.Text = "Saved locally in " + FeedbackStoreV170.FileName + " (" + FeedbackStoreV170.Load().Count + " total)."; return entry; }

            string url = FeedbackStoreV170.NewIssueUrl(entry);
            LastIssueUrlForTest = url;
            string token = FeedbackStoreV170.ConfiguredToken();
            if (token.Length == 0)
            {
                FeedbackStoreV170.CopyToClipboard(FeedbackStoreV170.IssueBody(entry));
                bool opened = FeedbackStoreV170.OpenUrl(url);
                entry.SendStatus = opened ? "opened_github_url" : "saved";
                try { FeedbackStoreV170.Update(entry); } catch { }
                StatusText.Text = opened
                    ? "Saved locally. Opened a pre-filled GitHub issue (" + entry.CategoryLabel + ") — review it and click Submit on GitHub."
                    : "Saved locally. Could not open the browser; use Copy All Feedback to share it.";
                return entry;
            }

            StatusText.Text = "Saved locally. Submitting the GitHub issue…";
            SubmitButton.IsEnabled = false;
            var disp = Dispatcher;
            SubmitTaskForTest = Task.Run(() =>
            {
                string issue = "";
                try { issue = FeedbackStoreV170.PostIssueApi(entry, token); } catch { issue = ""; }
                string created = issue;
                try
                {
                    disp.BeginInvoke(new Action(() =>
                    {
                        SubmitButton.IsEnabled = true;
                        if (!string.IsNullOrEmpty(created))
                        {
                            entry.SendStatus = "submitted_api"; entry.IssueUrl = created;
                            StatusText.Text = "Submitted GitHub issue: " + created;
                        }
                        else
                        {
                            FeedbackStoreV170.CopyToClipboard(FeedbackStoreV170.IssueBody(entry));
                            FeedbackStoreV170.OpenUrl(url);
                            entry.SendStatus = "api_failed_opened_url";
                            StatusText.Text = "Direct submission failed. Opened a pre-filled GitHub issue instead — review it and click Submit on GitHub.";
                        }
                        try { FeedbackStoreV170.Update(entry); } catch { }
                        RefreshPrevious();
                    }));
                }
                catch { }
            });
            return entry;
        }

        void ExportDiagnosticsBundleV180()
        {
            try
            {
                var sfd = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export Sanitized Diagnostics Bundle",
                    Filter = "ZIP archive (*.zip)|*.zip",
                    FileName = DiagnosticsExporterV180.DefaultZipFileName(),
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                };
                if (sfd.ShowDialog(this) != true) return;
                string err;
                bool ok = DiagnosticsExporterV180.ExportToPath(sfd.FileName, "", null, out err);
                StatusText.Foreground = ok ? B(0x3D, 0xD6, 0x8C) : B(0xFF, 0x9B, 0x9B);
                StatusText.Text = ok
                    ? "Exported sanitized diagnostics bundle to " + Path.GetFileName(sfd.FileName) + " (credentials, IPs, and usernames scrubbed)."
                    : "Diagnostics export failed: " + err;
            }
            catch (Exception ex) { StatusText.Text = "Diagnostics export failed: " + ex.Message; }
        }

        void ExportSummary()
        {
            try
            {
                string dest = Path.Combine(Path.GetDirectoryName(FeedbackStoreV170.StorePath()) ?? ".", "feedback_summary.txt");
                if (!Program.SelfTestRunV1422)
                {
                    var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "feedback_summary.txt", Filter = "Text file (*.txt)|*.txt", Title = "Export feedback summary" };
                    if (dlg.ShowDialog(this) != true) return;
                    dest = dlg.FileName;
                }
                File.WriteAllText(dest, FeedbackStoreV170.AggregatedSummary(), new UTF8Encoding(false));
                StatusText.Text = "Exported feedback summary to " + Path.GetFileName(dest) + ".";
            }
            catch (Exception ex) { StatusText.Text = "Export failed: " + ex.Message; }
        }

        void RefreshPrevious()
        {
            try
            {
                PreviousBox.Items.Clear();
                var list = FeedbackStoreV170.Load();
                if (list.Count == 0) { PreviousBox.Items.Add("(none yet)"); }
                for (int i = list.Count - 1; i >= 0; i--)
                    PreviousBox.Items.Add("[" + list[i].CategoryLabel + "] " + list[i].Title + "  — " + list[i].SendStatus);
                PreviousBox.SelectedIndex = 0;
            }
            catch { }
        }

        static TextBlock Label(string t) { return new TextBlock { Text = t, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = B(0xB8, 0xC4, 0xDC), Margin = new Thickness(0, 0, 0, 3) }; }

        static TextBox Input(bool multi)
        {
            return new TextBox
            {
                Background = B(0x15, 0x1C, 0x2D), Foreground = Brushes.White, CaretBrush = Brushes.White,
                BorderBrush = B(0x33, 0x41, 0x5E), BorderThickness = new Thickness(1), Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 8), FontSize = 12.5,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
                MinHeight = multi ? 120 : 0
            };
        }

        static Button MakeBtn(string text, bool primary)
        {
            var b = new Button
            {
                Content = text, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 4), FontSize = 12, FontWeight = FontWeights.SemiBold,
                Cursor = System.Windows.Input.Cursors.Hand, BorderThickness = new Thickness(1),
                Background = primary ? B(0x25, 0x4E, 0xA8) : B(0x1B, 0x22, 0x35),
                BorderBrush = primary ? B(0x5B, 0x8C, 0xFF) : B(0x36, 0x42, 0x5E),
                Foreground = Brushes.White
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            return b;
        }
    }

    public partial class MainWindow
    {
        public FeedbackDialogV170 LastFeedbackDialogForTestV170 = null;

        // v1.7.0: Help dropdown = Crash Logs, Power user diagnostics, Troubleshoot, Feedback + remaining tools under "More Tools ▸".
        public ContextMenu BuildHelpContextMenuV170()
        {
            if (EmulatorModeV200.On) return BuildEmulatorHelpMenuV200();   // v2.0.0
            var full = BuildToolsContextMenuForTestV166();
            var cm = new ContextMenu();
            bool hasSd = ToolSdRootV1514().Length > 0;
            bool hasFtp = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Ftp;
            Action<string, string, Action, bool> add = (label, tag, act, enabled) => { var mi = new MenuItem { Header = label, Tag = tag, IsEnabled = enabled }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            add("Crash Logs (Atmosphère crash decoder)…", "HelpCrashLogsV170", () => ShowToolWindowV1514(BuildCrashLogsDialogV1514()), hasSd || hasFtp);

            var diag = new MenuItem { Header = "Power user diagnostics", Tag = "HelpPowerUserV170" };
            MenuItem oldDiag = null;
            foreach (var it in full.Items) { var mi = it as MenuItem; if (mi != null && Convert.ToString(mi.Header) == "Power-User & Diagnostics") oldDiag = mi; }
            if (oldDiag != null)
            {
                var subs = new List<object>();
                foreach (var c in oldDiag.Items) subs.Add(c);
                oldDiag.Items.Clear();
                foreach (var c in subs) diag.Items.Add(c);
            }
            cm.Items.Add(diag);
            add("Troubleshoot…", "HelpTroubleshootV170", () => ShowToolWindowV1514(BuildTroubleshootHubDialogV166()), true);
            add("Feedback…", "HelpFeedbackV170", () => OpenFeedbackDialogV170(), true);

            // v1.7.1: no "More Tools ▸" here; the regular tools live in the separate "Tools ▾" toolbar button again.
            return cm;
        }

        // v1.7.1: separate "Tools ▾" menu = the 1.6.9 Tools menu minus the items that now live in "Help ▾"
        // (Crash Logs, Troubleshoot, and the Power-User & Diagnostics submenu).
        public ContextMenu BuildToolsOnlyContextMenuV171()
        {
            if (EmulatorModeV200.On) return BuildEmulatorToolsMenuV200();   // v2.0.0
            var full = BuildToolsContextMenuForTestV166();
            var cm = new ContextMenu();
            var rest = new List<object>();
            foreach (var it in full.Items) rest.Add(it);
            full.Items.Clear();
            foreach (var it in rest)
            {
                var mi = it as MenuItem;
                if (mi != null)
                {
                    string h = Convert.ToString(mi.Header) ?? "";
                    if (h.StartsWith("Crash Logs") || h.StartsWith("Troubleshoot") || h == "Power-User & Diagnostics") continue;
                }
                cm.Items.Add(it);
            }
            while (cm.Items.Count > 0 && cm.Items[0] is Separator) cm.Items.RemoveAt(0);
            return cm;
        }

        public FeedbackDialogV170 OpenFeedbackDialogV170()
        {
            var dlg = new FeedbackDialogV170(this);
            LastFeedbackDialogForTestV170 = dlg;
            FeedbackDialogV170.LastOpenedForTest = dlg;
            ShowToolWindowV1514(dlg);
            return dlg;
        }
    }
}
