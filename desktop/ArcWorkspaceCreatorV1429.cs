// v1.4.29: ARCropolis Workspace (Preset) Creator — compact "+ New Workspace" button beside the
// "ARCropolis:" dropdown on the Smash Mods page, plus a dark dialog to create a new workspace in
// ARCropolis's native format (crates/config: workspace_list maps "<name>" -> preset file "<name>",
// the preset file is a JSON array of hash40 allowlist values; new workspaces start as []).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public enum ArcWorkspaceStartV1429 { Empty, CopyCurrent, WifiSafeOnly }

    public class ArcWorkspaceCreateResultV1429
    {
        public bool Ok;
        public string Message = "";
        public string Dir = "", Name = "", Key = "", PresetFile = "";
        public List<string> Tokens = new List<string>();
        public string BackupNote = "";
    }

    public static class ArcWorkspaceCreatorV1429
    {
        public const int MaxNameLength = 32;

        public static string JsonEscape(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s ?? "")
            {
                if (ch == '"' || ch == '\\') { sb.Append('\\'); sb.Append(ch); }
                else if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        static string JsonUnescape(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s ?? "";
            return Regex.Replace(s, "\\\\(.)", m => m.Groups[1].Value == "n" ? "\n" : m.Groups[1].Value);
        }

        // Ordered workspace_list entries (name -> preset file).
        public static List<KeyValuePair<string, string>> ParseWorkspaceList(string json)
        {
            var res = new List<KeyValuePair<string, string>>();
            foreach (Match m in Regex.Matches(json ?? "", "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                res.Add(new KeyValuePair<string, string>(JsonUnescape(m.Groups[1].Value), JsonUnescape(m.Groups[2].Value)));
            return res;
        }

        public static string FormatWorkspaceList(IEnumerable<KeyValuePair<string, string>> entries)
        {
            return "{" + string.Join(",", entries.Select(e => "\"" + JsonEscape(e.Key) + "\":\"" + JsonEscape(e.Value) + "\"").ToArray()) + "}";
        }

        public static string ReadText(ISwitchFs fs, string rel)
        {
            try
            {
                if (fs == null || !fs.Exists(rel)) return null;
                var b = fs.ReadBytes(rel, 8 * 1024 * 1024);
                return b == null ? null : Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
            }
            catch { return null; }
        }

        static readonly char[] UnsafeChars = { '"', '\\', '/', ':', '*', '?', '<', '>', '|' };

        // Returns null when valid, otherwise the reason.
        public static string ValidateName(string raw, IEnumerable<string> existingNames, ISwitchFs fs, string dir)
        {
            string name = (raw ?? "").Trim();
            if (name.Length == 0) return "Enter a workspace name.";
            if (name.Length > MaxNameLength) return "That name is too long (max " + MaxNameLength + " characters).";
            if (name.Any(c => char.IsControl(c)) || name.IndexOfAny(UnsafeChars) >= 0) return "That name contains a character that can't be used: \" \\ / : * ? < > |";
            if (name.StartsWith(".", StringComparison.Ordinal) || name.EndsWith(".", StringComparison.Ordinal)) return "A workspace name can't start or end with a dot.";
            string[] reserved = { "workspace", "workspace_list", "presets", "none", "legacy_discovery", "version" };
            if (reserved.Contains(name, StringComparer.OrdinalIgnoreCase)) return "\"" + name + "\" is reserved by ARCropolis. Choose another name.";
            if (existingNames != null && existingNames.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                return "There is already a workspace named \"" + name + "\".";
            if (fs != null && !string.IsNullOrEmpty(dir))
            {
                try { if (fs.Exists(dir + "/" + name)) return "A file named \"" + name + "\" already exists in the ARCropolis config folder."; } catch { }
            }
            return null;
        }

        public static List<string> ExistingWorkspaceNames(ISwitchFs fs, string dir)
        {
            var list = ParseWorkspaceList(ReadText(fs, dir + "/workspace_list"));
            var names = list.Select(e => e.Key).ToList();
            if (names.Count == 0) names.Add("Default");
            if (!names.Contains("None") && fs != null) { try { if (fs.Exists(dir + "/none")) names.Add("None"); } catch { } }
            return names;
        }

        static void PutText(IPushTarget target, string rel, string body)
        {
            string tmp = Path.GetTempFileName();
            try { File.WriteAllText(tmp, body, new UTF8Encoding(false)); target.Put(rel, tmp); }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static ulong TokVal(string t) { ulong v; return ulong.TryParse(t, out v) ? (v & 0xFFFFFFFFFFul) : 0; }

        // Creates the workspace. current = the workspace selected in the dropdown (profile dir + preset to copy).
        public static ArcWorkspaceCreateResultV1429 Create(ISwitchFs fs, IPushTarget target, ArcWorkspaceChoice current,
            string rawName, ArcWorkspaceStartV1429 start, IEnumerable<string> wifiSafeFolders)
        {
            var res = new ArcWorkspaceCreateResultV1429();
            if (fs == null || target == null) { res.Message = "No Switch / SD card connection is available."; return res; }
            string dir = current != null ? current.Dir : "";
            if (string.IsNullOrEmpty(dir)) { res.Message = "No ARCropolis profile folder was found (sd:/ultimate/arcropolis/config/<uid>/<uid>/)."; return res; }
            var existing = ExistingWorkspaceNames(fs, dir);
            string err = ValidateName(rawName, existing, fs, dir);
            if (err != null) { res.Message = err; return res; }
            string name = rawName.Trim();

            // Build the starting preset.
            var tokens = new List<string>();
            if (start == ArcWorkspaceStartV1429.CopyCurrent)
            {
                string pf = current.PresetFile;
                if (string.IsNullOrEmpty(pf)) pf = current.Workspace == "Default" ? "presets" : current.Workspace;
                string body = ReadText(fs, dir + "/" + pf);
                if (body == null && pf != "presets") body = ReadText(fs, dir + "/presets");
                tokens = ArcPresetToggleV1422.ParseTokens(body ?? "[]");
            }
            else if (start == ArcWorkspaceStartV1429.WifiSafeOnly)
            {
                var seen = new HashSet<ulong>();
                foreach (var f in wifiSafeFolders ?? new string[0])
                {
                    if (string.IsNullOrEmpty(f) || f.StartsWith(".", StringComparison.Ordinal)) continue;
                    string t = ArcPresetReader.Hash40("sd:/ultimate/mods/" + f).ToString();
                    if (seen.Add(TokVal(t))) tokens.Add(t);
                }
            }

            string listRel = dir + "/workspace_list";
            string presetRel = dir + "/" + name;
            string listBody = ReadText(fs, listRel);
            var entries = ParseWorkspaceList(listBody);
            if (entries.Count == 0) entries.Add(new KeyValuePair<string, string>("Default", "presets"));
            entries.Add(new KeyValuePair<string, string>(name, name));   // ARCropolis native: new workspace "<name>" -> preset file "<name>"

            BackupManager.Begin("arc_workspace_create");
            string note = "";
            try
            {
                BackupManager.BeforeChange(target, listRel);
                BackupManager.BeforeChange(target, presetRel);
                PutText(target, presetRel, ArcPresetToggleV1422.FormatPreset(tokens));
                PutText(target, listRel, FormatWorkspaceList(entries));
                // Verify
                var after = ParseWorkspaceList(ReadText(fs, listRel));
                bool listed = after.Any(e => e.Key == name && e.Value == name);
                var written = ArcPresetToggleV1422.ParseTokens(ReadText(fs, presetRel) ?? "");
                bool presetOk = fs.Exists(presetRel) && written.Select(TokVal).OrderBy(x => x).SequenceEqual(tokens.Select(TokVal).OrderBy(x => x));
                bool kept = entries.Take(entries.Count - 1).All(e => after.Any(a => a.Key == e.Key && a.Value == e.Value));
                if (!listed || !presetOk || !kept)
                {
                    res.Message = "Could not create workspace \"" + name + "\": the ARCropolis config did not update as expected.";
                    return res;
                }
                res.Ok = true;
                res.Dir = dir; res.Name = name; res.PresetFile = name; res.Key = dir + "|" + name;
                res.Tokens = tokens;
                string startLabel = start == ArcWorkspaceStartV1429.Empty ? "empty" : start == ArcWorkspaceStartV1429.CopyCurrent ? "copied from " + current.Workspace : "Wi-Fi Safe mods only";
                res.Message = "Created ARCropolis workspace \"" + name + "\" (" + startLabel + ", " + tokens.Count + " enabled mod(s)) in sd:/" + dir + "/. The Switch's active workspace (workspace file) was not changed.";
            }
            catch (Exception ex)
            {
                res.Message = "Could not create workspace \"" + name + "\": " + ex.Message;
            }
            finally { note = BackupManager.End(); }
            res.BackupNote = note ?? "";
            if (res.Ok && !string.IsNullOrEmpty(note)) res.Message += " " + note;
            return res;
        }
    }

    // Dark dialog: name + starting mod list.
    public class ArcNewWorkspaceDialogV1429 : Window
    {
        public class Decision { public bool Confirmed; public string Name = ""; public ArcWorkspaceStartV1429 Start = ArcWorkspaceStartV1429.Empty; public string ProfileDir = ""; }   // v1.4.37: chosen profile dir
        public static Func<List<string>, string, Decision> DecisionHookForTest = null;

        // v1.4.37: one Switch user profile (sd:/ultimate/arcropolis/config/<uid>/<uid>/) offered in the Profile dropdown.
        public class ProfileOptionV1437
        {
            public string Dir = "", Label = "", CopyWorkspace = "";
            public List<string> ExistingNames = new List<string>();
            public override string ToString() { return Label; }
        }

        TextBox nameBox;
        TextBlock errorText;
        RadioButton rbEmpty, rbCopy, rbWifi;
        List<string> existing;
        readonly ISwitchFs fs;
        string dir;
        // v1.4.37: Profile dropdown
        ComboBox profileBoxV1437;
        TextBlock destTextV1437;
        readonly List<ProfileOptionV1437> profilesV1437;
        public ComboBox ProfileBoxForTestV1437 { get { return profileBoxV1437; } }
        public TextBlock DestTextForTestV1437 { get { return destTextV1437; } }
        public RadioButton CopyRadioForTestV1437 { get { return rbCopy; } }
        public ProfileOptionV1437 SelectedProfileV1437 { get { return profileBoxV1437 != null ? profileBoxV1437.SelectedItem as ProfileOptionV1437 : null; } }
        public Decision Result = new Decision();

        public TextBox NameBoxForTest { get { return nameBox; } }
        public TextBlock ErrorTextForTest { get { return errorText; } }

        public ArcNewWorkspaceDialogV1429(Window owner, List<string> existingNames, string currentWorkspace, ISwitchFs fs_, string dir_)
            : this(owner, existingNames, currentWorkspace, fs_, dir_, null) { }

        public ArcNewWorkspaceDialogV1429(Window owner, List<string> existingNames, string currentWorkspace, ISwitchFs fs_, string dir_, List<ProfileOptionV1437> profiles_)
        {
            profilesV1437 = profiles_;
            existing = existingNames ?? new List<string>();
            fs = fs_; dir = dir_;
            Title = "New ARCropolis Workspace";
            Width = 480;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null) Owner = owner;
            var fg = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
            var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xC2));
            Background = new SolidColorBrush(Color.FromRgb(0x16, 0x1A, 0x24));
            Foreground = fg;
            SelfTestWindowGuardV1423.Apply(this);

            var root = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            root.Children.Add(new TextBlock { Text = "Create a New ARCropolis Workspace", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = fg, Margin = new Thickness(0, 0, 0, 10) });
            // v1.4.37: Profile selector near the top of the dialog.
            if (profilesV1437 != null && profilesV1437.Count > 0)
            {
                var prow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4) };
                var pl = new TextBlock { Text = "Profile:", Foreground = muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                DockPanel.SetDock(pl, Dock.Left);
                prow.Children.Add(pl);
                profileBoxV1437 = new ComboBox
                {
                    Height = 28, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x33)), Foreground = fg,
                    ToolTip = "Switch user profile (sd:/ultimate/arcropolis/config/<uid>/) that the new workspace is created in."
                };
                ComboThemeV1424.ApplyToCombo(profileBoxV1437);
                foreach (var po in profilesV1437) profileBoxV1437.Items.Add(po);
                var pre = profilesV1437.FirstOrDefault(po => po.Dir == dir) ?? profilesV1437[0];
                profileBoxV1437.SelectedItem = pre;
                prow.Children.Add(profileBoxV1437);
                root.Children.Add(prow);
                destTextV1437 = new TextBlock { Text = "", Foreground = muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
                root.Children.Add(destTextV1437);
                ApplyProfileV1437(pre, existingNames);
            }
            root.Children.Add(new TextBlock { Text = "Workspace name", Foreground = muted, Margin = new Thickness(0, 0, 0, 4) });
            nameBox = new TextBox
            {
                Height = 28, FontSize = 13, Padding = new Thickness(6, 3, 6, 3), MaxLength = ArcWorkspaceCreatorV1429.MaxNameLength,
                Background = new SolidColorBrush(Color.FromRgb(0x23, 0x27, 0x33)), Foreground = fg, CaretBrush = fg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x5C)), BorderThickness = new Thickness(1)
            };
            root.Children.Add(nameBox);
            errorText = new TextBlock { Text = "", Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8A)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6), MinHeight = 16 };
            root.Children.Add(errorText);

            var card = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x24, 0x33)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x32, 0x3D, 0x54)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 10) };
            var cs = new StackPanel();
            cs.Children.Add(new TextBlock { Text = "Starting mod list", Foreground = muted, Margin = new Thickness(0, 0, 0, 6) });
            Func<string, bool, RadioButton> mk = (label, chk) => new RadioButton { Content = label, Foreground = fg, IsChecked = chk, GroupName = "start", Margin = new Thickness(0, 3, 0, 3) };
            rbEmpty = mk("Empty (all mods disabled)", true);
            rbCopy = mk("Copy Current Workspace" + (string.IsNullOrEmpty(currentWorkspace) ? "" : " (" + currentWorkspace + ")"), false);
            if (profileBoxV1437 != null && SelectedProfileV1437 != null && !string.IsNullOrEmpty(SelectedProfileV1437.CopyWorkspace))
                rbCopy.Content = "Copy Current Workspace (" + SelectedProfileV1437.CopyWorkspace + ")";
            rbWifi = mk("Wi-Fi Safe Mods Only", false);
            cs.Children.Add(rbEmpty); cs.Children.Add(rbCopy); cs.Children.Add(rbWifi);
            card.Child = cs;
            root.Children.Add(card);
            root.Children.Add(new TextBlock
            {
                Text = "The new workspace is written in ARCropolis's native format (workspace_list entry + its own preset file). Existing ARCropolis config files are backed up first. The Switch's active in-game workspace is not changed.",
                Foreground = muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10)
            });

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = "Cancel", MinWidth = 84, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0), Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x31, 0x42)), Foreground = fg, BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x5C)), IsCancel = true };
            var create = new Button { Content = "Create Workspace", MinWidth = 130, Padding = new Thickness(12, 4, 12, 4), Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x6F, 0xD6)), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0x8B, 0xF0)), FontWeight = FontWeights.SemiBold, IsDefault = true };
            cancel.Click += (s, e) => { Result.Confirmed = false; try { DialogResult = false; } catch { } Close(); };
            create.Click += (s, e) =>
            {
                var selP = SelectedProfileV1437;   // v1.4.37: validate against the chosen target profile
                if (selP != null) { dir = selP.Dir; existing = selP.ExistingNames ?? new List<string>(); }
                string err = ArcWorkspaceCreatorV1429.ValidateName(nameBox.Text, existing, fs, dir);
                if (err != null) { errorText.Text = err; nameBox.Focus(); return; }
                Result.Confirmed = true;
                Result.Name = nameBox.Text.Trim();
                Result.Start = rbCopy.IsChecked == true ? ArcWorkspaceStartV1429.CopyCurrent : rbWifi.IsChecked == true ? ArcWorkspaceStartV1429.WifiSafeOnly : ArcWorkspaceStartV1429.Empty;
                Result.ProfileDir = dir ?? "";
                try { DialogResult = true; } catch { }
                Close();
            };
            btns.Children.Add(cancel); btns.Children.Add(create);
            root.Children.Add(btns);
            Content = root;
            Loaded += (s, e) => nameBox.Focus();
            if (profileBoxV1437 != null)
                profileBoxV1437.SelectionChanged += (s, e) =>
                {
                    var po = SelectedProfileV1437;
                    if (po == null) return;
                    ApplyProfileV1437(po, null);
                    if (errorText != null && !string.IsNullOrEmpty(nameBox.Text))
                        errorText.Text = ArcWorkspaceCreatorV1429.ValidateName(nameBox.Text, existing, fs, dir) ?? "";
                    else if (errorText != null) errorText.Text = "";
                };
        }

        // v1.4.37: point the dialog at a profile: existing names for duplicate checks, destination preview, copy label.
        void ApplyProfileV1437(ProfileOptionV1437 po, List<string> fallbackExisting)
        {
            if (po == null) return;
            dir = po.Dir;
            existing = po.ExistingNames ?? fallbackExisting ?? new List<string>();
            if (destTextV1437 != null)
            {
                string nm = nameBox != null ? (nameBox.Text ?? "").Trim() : "";
                destTextV1437.Text = "Destination: sd:/" + po.Dir + "/" + (nm.Length > 0 ? nm : "<name>") + "   ·   existing workspaces: " + string.Join(", ", existing.ToArray());
                destTextV1437.ToolTip = destTextV1437.Text;
            }
            if (rbCopy != null) rbCopy.Content = "Copy Current Workspace" + (string.IsNullOrEmpty(po.CopyWorkspace) ? "" : " (" + po.CopyWorkspace + ")");
            if (nameBox != null && destHookedV1437 == false) { destHookedV1437 = true; nameBox.TextChanged += (s, e) => { var p2 = SelectedProfileV1437; if (p2 != null) ApplyProfileV1437PreviewOnly(p2); }; }
        }
        bool destHookedV1437 = false;
        void ApplyProfileV1437PreviewOnly(ProfileOptionV1437 po)
        {
            if (destTextV1437 == null || po == null) return;
            string nm = (nameBox.Text ?? "").Trim();
            destTextV1437.Text = "Destination: sd:/" + po.Dir + "/" + (nm.Length > 0 ? nm : "<name>") + "   ·   existing workspaces: " + string.Join(", ", (po.ExistingNames ?? new List<string>()).ToArray());
            destTextV1437.ToolTip = destTextV1437.Text;
        }
    }

    public partial class MainWindow
    {
        Button newWorkspaceBtnV1429;
        public Button NewWorkspaceButtonForTestV1429 { get { return newWorkspaceBtnV1429; } }
        public volatile bool NewWorkspaceDoneForTestV1429 = true;
        public ArcWorkspaceCreateResultV1429 LastNewWorkspaceResultForTestV1429;

        Button BuildNewWorkspaceButtonV1429()
        {
            var b = MakeButton("+ New Workspace", false, (s, e) => OpenNewWorkspaceDialogV1429());
            b.Tag = "NewWorkspaceV1429";
            b.FontSize = 11.5;
            b.Padding = new Thickness(8, 3, 8, 3);
            b.Margin = new Thickness(4, 0, 2, 0);
            b.Height = 26;
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x3A, 0x5A));
            b.BorderBrush = new SolidColorBrush(Color.FromRgb(0x6F, 0xB6, 0xF5));
            b.Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0xEE, 0xFF));
            b.ToolTip = "Create a new ARCropolis workspace (preset) in the selected profile: Empty, Copy Current Workspace, or Wi-Fi Safe Mods Only.";
            b.Visibility = Visibility.Collapsed;
            newWorkspaceBtnV1429 = b;
            return b;
        }

        void UpdateNewWorkspaceButtonVisibilityV1429()
        {
            if (newWorkspaceBtnV1429 == null) return;
            bool smash = activePage == AppPage.Smash;
            bool haveArc = (ArcPresetReader.LastChoices != null && ArcPresetReader.LastChoices.Count > 0) || (arcProfileBoxV1420 != null && arcProfileBoxV1420.Items.Count > 0);
            newWorkspaceBtnV1429.Visibility = smash && haveArc ? Visibility.Visible : Visibility.Collapsed;
            UpdateOfflineDisabledControlsV1510();   // v1.5.10
            SyncArcGroupPanelV189();
        }

        ArcWorkspaceChoice CurrentArcChoiceV1429()
        {
            var c = arcProfileBoxV1420 != null ? arcProfileBoxV1420.SelectedItem as ArcWorkspaceChoice : null;
            if (c != null && !string.IsNullOrEmpty(c.Dir)) return c;
            var list = ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>();
            return ArcPresetReader.PickChoice(list, ArcPresetReader.SelectedChoiceKey);
        }

        ISwitchFs OpenArcFsV1429()
        {
            ISwitchFs fs = null;
            if (ToggleSourceHookForTest != null) fs = ToggleSourceHookForTest();
            else if (LocalInstallSourceHookForTestV1428 != null) fs = LocalInstallSourceHookForTestV1428();
            else if (!isTestMode) { var l = new List<string>(); string kind; fs = SwitchScanner.OpenSource(AppSettings.Load(), scanModeOverride, l, out kind); }
            return fs;
        }

        ISwitchFs OpenArcFsSafeV1437() { try { return OpenArcFsV1429(); } catch { return null; } }

        List<string> WifiSafeFoldersV1429()
        {
            var res = new List<string>();
            foreach (var r in smashRows)
            {
                if (r == null || !ArcPresetToggleV1422.IsArcModsRow(r)) continue;
                string label = r.SafetyLabel;
                if (string.IsNullOrEmpty(label)) { try { var sa = SafetyClassifier.AssessRow(r); label = sa != null ? sa.Label : ""; } catch { } }
                if (label != "Wi-Fi Safe") continue;
                string f = ModConflictDetector.ExtractModFolderName(r);
                if (!string.IsNullOrEmpty(f) && !res.Contains(f, StringComparer.OrdinalIgnoreCase)) res.Add(f);
            }
            return res;
        }

        public void OpenNewWorkspaceDialogV1429()
        {
            try
            {
                var cur = CurrentArcChoiceV1429();
                ISwitchFs fs = null;
                try { fs = OpenArcFsV1429(); } catch { }
                string dir = cur != null ? cur.Dir : "";
                List<string> existing;
                if (fs != null && !string.IsNullOrEmpty(dir)) existing = ArcWorkspaceCreatorV1429.ExistingWorkspaceNames(fs, dir);
                else existing = (ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>()).Where(c => c != null && (string.IsNullOrEmpty(dir) || c.Dir == dir)).Select(c => c.Workspace).ToList();

                ArcNewWorkspaceDialogV1429.Decision d;
                if (ArcNewWorkspaceDialogV1429.DecisionHookForTest != null) d = ArcNewWorkspaceDialogV1429.DecisionHookForTest(existing, cur != null ? cur.Workspace : "");
                else
                {
                    var profiles = BuildNewWorkspaceProfilesV1437(fs, cur);   // v1.4.37
                    var dlg = new ArcNewWorkspaceDialogV1429(this, existing, cur != null ? cur.Workspace : "", fs, dir, profiles);
                    LastNewWorkspaceDialogForTestV1437 = dlg;
                    dlg.ShowDialog();
                    d = dlg.Result;
                }
                if (d == null || !d.Confirmed) { AppendLog("New ARCropolis workspace cancelled."); return; }
                CreateArcWorkspaceV1429(d.Name, d.Start, d.ProfileDir);   // v1.4.37: chosen profile
            }
            catch (Exception ex) { AppendLog("Could not open New Workspace dialog: " + ex.Message); }
        }

        public ArcNewWorkspaceDialogV1429 LastNewWorkspaceDialogForTestV1437;

        // v1.4.37: every discovered Switch profile (ARCropolis user config dir) with a friendly label matching the
        // main ARCropolis picker ("Profile N (…tail)"), its workspace count, "(Latest)" for the newest profile,
        // and a "(current)" tag on the currently selected profile.
        public List<ArcNewWorkspaceDialogV1429.ProfileOptionV1437> BuildNewWorkspaceProfilesV1437(ISwitchFs fs, ArcWorkspaceChoice cur)
        {
            var res = new List<ArcNewWorkspaceDialogV1429.ProfileOptionV1437>();
            var choices = new List<ArcWorkspaceChoice>();
            if (fs != null) { try { choices = ArcPresetReader.ListChoices(fs) ?? new List<ArcWorkspaceChoice>(); } catch { choices = new List<ArcWorkspaceChoice>(); } }
            if (choices.Count == 0) choices = new List<ArcWorkspaceChoice>(ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>());
            if (cur != null && !string.IsNullOrEmpty(cur.Dir) && !choices.Any(c => c != null && c.Dir == cur.Dir)) choices.Add(cur);
            var dirs = choices.Where(c => c != null && !string.IsNullOrEmpty(c.Dir)).GroupBy(c => c.Dir)
                .OrderBy(g => g.Min(c => c.UserNumberV202 <= 0 ? 999 : c.UserNumberV202)).ThenBy(g => UserNamesV202.UidKeyV202(g.Key), StringComparer.OrdinalIgnoreCase).ToList();   // v2.0.2: User 1, User 2, ... order
            foreach (var g in dirs)
            {
                var first = g.OrderBy(c => c.IsActiveWorkspace ? 0 : 1).First();
                int rank = g.Min(c => c.ProfileRank <= 0 ? 99 : c.ProfileRank);
                List<string> names;
                if (fs != null) names = ArcWorkspaceCreatorV1429.ExistingWorkspaceNames(fs, g.Key);
                else names = g.Select(c => c.Workspace).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
                int wsCount = names.Count;
                bool isCur = cur != null && cur.Dir == g.Key;
                string copyWs;
                if (isCur && !string.IsNullOrEmpty(cur.Workspace)) copyWs = cur.Workspace;
                else { var act = g.FirstOrDefault(c => c.IsActiveWorkspace) ?? first; copyWs = act.Workspace; }
                string who = UserNamesV202.UserLabelForV202(g.Key, g);   // v2.0.2: nickname or "User N"
                string label = who + " · " + wsCount + " workspace" + (wsCount == 1 ? "" : "s")
                    + (rank == 1 && dirs.Count > 1 ? " (Latest)" : "") + (isCur ? " (current)" : "");
                res.Add(new ArcNewWorkspaceDialogV1429.ProfileOptionV1437 { Dir = g.Key, Label = label, CopyWorkspace = copyWs ?? "", ExistingNames = names });
            }
            return res;
        }

        // v1.4.37: the ARCropolis choice used as the target/copy source for a chosen profile dir.
        ArcWorkspaceChoice ChoiceForProfileDirV1437(string profileDir, ArcWorkspaceChoice cur, ISwitchFs fs)
        {
            if (string.IsNullOrEmpty(profileDir) || (cur != null && cur.Dir == profileDir)) return cur;
            var list = new List<ArcWorkspaceChoice>();
            if (fs != null) { try { list = ArcPresetReader.ListChoices(fs) ?? list; } catch { } }
            if (!list.Any(c => c != null && c.Dir == profileDir)) list.AddRange(ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>());
            var inDir = list.Where(c => c != null && c.Dir == profileDir).ToList();
            var pick = inDir.FirstOrDefault(c => c.IsActiveWorkspace) ?? inDir.FirstOrDefault();
            return pick ?? new ArcWorkspaceChoice { Dir = profileDir, Workspace = "Default", PresetFile = "presets" };
        }

        public void CreateArcWorkspaceV1429(string name, ArcWorkspaceStartV1429 start) { CreateArcWorkspaceV1429(name, start, null); }

        public void CreateArcWorkspaceV1429(string name, ArcWorkspaceStartV1429 start, string profileDir)
        {
            if (EmulatorModeV200.On && !ConfirmEmulatorWriteV200("creating an ARCropolis workspace")) return;   // v2.0.0
            var cur = ChoiceForProfileDirV1437(profileDir, CurrentArcChoiceV1429(), OpenArcFsSafeV1437());
            var wifi = WifiSafeFoldersV1429();
            NewWorkspaceDoneForTestV1429 = false;
            SetRowStatusMessage("Creating ARCropolis workspace \"" + (name ?? "").Trim() + "\"…");
            var t = new Thread(() =>
            {
                ArcWorkspaceCreateResultV1429 res;
                List<ArcWorkspaceChoice> choices = null;
                ISwitchFs fs = null;
                try
                {
                    fs = OpenArcFsV1429();
                    var target = fs != null ? PushEngine.Wrap(fs, null) : null;
                    int hb = target != null && !isTestMode ? PushEngine.HeartbeatState(target) : 0;
                    if (hb == 1)
                    {
                        res = new ArcWorkspaceCreateResultV1429 { Message = "Could not create the workspace: Smash is running on the Switch. Close Smash (return to the Home Menu) and try again. Nothing was changed." };
                    }
                    else res = ArcWorkspaceCreatorV1429.Create(fs, target, cur, name, start, wifi);
                    if (res.Ok)
                    {
                        ArcPresetReader.InvalidateFreshChoicesV1422();
                        choices = ArcPresetReader.ListChoices(fs);
                    }
                }
                catch (Exception ex) { res = new ArcWorkspaceCreateResultV1429 { Message = "Could not create the workspace: " + ex.Message }; }
                var r2 = res; var ch = choices; var fs2 = fs;
                Dispatcher.BeginInvoke(new Action(() => FinishCreateArcWorkspaceV1429(r2, ch, fs2)));
            });
            t.IsBackground = true;
            t.Start();
        }

        void FinishCreateArcWorkspaceV1429(ArcWorkspaceCreateResultV1429 res, List<ArcWorkspaceChoice> choices, ISwitchFs fs)
        {
            try
            {
                LastNewWorkspaceResultForTestV1429 = res;
                AppendLog(res.Message);
                SetRowStatusMessage(res.Message);
                if (!res.Ok) return;
                if (choices != null && choices.Count > 0)
                {
                    ArcPresetReader.RememberChoicesV1422(fs, choices);
                    try { ArcProfileChoicesCacheV1422.Save(choices); } catch { }
                }
                else
                {
                    // Fallback: add to the in-memory list.
                    var list = new List<ArcWorkspaceChoice>(ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>());
                    list.Add(new ArcWorkspaceChoice { Dir = res.Dir, Workspace = res.Name, PresetFile = res.PresetFile, HasPresetFile = true });
                    ArcPresetReader.LastChoices = list;
                }
                // Make sure the new workspace is in the local preset cache with its hashes.
                var created = (ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>()).FirstOrDefault(c => c != null && c.Key == res.Key);
                if (created == null)
                {
                    var proto = (ArcPresetReader.LastChoices ?? new List<ArcWorkspaceChoice>()).FirstOrDefault(c => c != null && c.Dir == res.Dir);
                    created = new ArcWorkspaceChoice { Dir = res.Dir, Workspace = res.Name, PresetFile = res.PresetFile, HasPresetFile = true, ProfileRank = proto != null ? proto.ProfileRank : 1, UidTail = proto != null ? proto.UidTail : "", UserNumberV202 = proto != null ? proto.UserNumberV202 : 0, NicknameV202 = proto != null ? proto.NicknameV202 : "", UserLabelV202 = proto != null ? proto.UserLabelV202 : "" };
                    ArcPresetReader.LastChoices.Add(created);
                }
                created.Hashes = new HashSet<ulong>(res.Tokens.Select(ArcWorkspaceCreatorV1429.TokVal));
                created.HasPresetFile = true;
                ArcPresetCacheV1426.StoreChoices(new List<ArcWorkspaceChoice> { created });
                RefreshArcProfileChoicesV1420();
                SelectArcProfileV1426(res.Key, true);   // selects it, applies cached preset, refreshes Smash rows in place
                UpdateArcProfilePickerVisibilityV1420();
                UpdateNewWorkspaceButtonVisibilityV1429();
            }
            catch (Exception ex) { AppendLog("Workspace created, but refreshing the view failed: " + ex.Message); }
            finally { NewWorkspaceDoneForTestV1429 = true; }
        }
    }
}
