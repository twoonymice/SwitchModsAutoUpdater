
// v1.5.4: "Eject SD" safe-eject button (only while the active target is an SD card) + gentle reminder when an SD card
// disconnects without having been safely ejected. Windows-safe: refuses C:\ / the Windows drive / non-removable / non-root paths,
// runs on a background thread, tries Win32 lock + dismount + eject first and falls back to the Shell "Eject" verb.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public sealed class SafeEjectResultV154
    {
        public bool Ok;
        public bool Refused;
        public string Root = "";
        public string Message = "";
        public string Method = "";
    }

    public static class SafeEjectSdV154
    {
        // Self-tests replace the real eject so no real drive is ever touched.
        public static Func<string, SafeEjectResultV154> EjectHookForTest;
        // Self-tests can override the drive type lookup (root -> DriveType).
        public static Func<string, DriveType> DriveTypeHookForTest;

        public static string NormalizeRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            string p = path.Trim().Trim('"');
            if (p.Length == 2 && char.IsLetter(p[0]) && p[1] == ':') p += "\\";
            if (p.Length != 3 || !char.IsLetter(p[0]) || p[1] != ':' || (p[2] != '\\' && p[2] != '/')) return "";
            return char.ToUpperInvariant(p[0]) + ":\\";
        }

        public static string ValidateRoot(string path, out string root)
        {
            root = NormalizeRoot(path);
            if (root.Length == 0) return "Refused: '" + path + "' is not a single drive root like F:\\.";
            string sys = "";
            try { sys = NormalizeRoot(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? ""); } catch { }
            if (root == "C:\\" || (sys.Length > 0 && string.Equals(root, sys, StringComparison.OrdinalIgnoreCase)))
                return "Refused: " + root + " is the system drive and can never be ejected.";
            DriveType dt;
            try { dt = DriveTypeHookForTest != null ? DriveTypeHookForTest(root) : new DriveInfo(root).DriveType; }
            catch { return "Refused: could not read the drive type of " + root + "."; }
            if (dt != DriveType.Removable)
                return "Refused: " + root + " is not a removable drive (" + dt + ").";
            return null;
        }

        public static string FailMessage(string root)
        {
            return "Could not safely eject " + root + " — close any open Explorer windows or files on the SD card and try again.";
        }

        public static string SuccessMessage(string root)
        {
            return "Safely ejected " + root + " — you can unplug the SD card or close USB Tools in Hekate.";
        }

        // Call on a background thread.
        public static SafeEjectResultV154 Eject(string path)
        {
            var res = new SafeEjectResultV154();
            string root;
            string refuse = ValidateRoot(path, out root);
            res.Root = root.Length > 0 ? root : (path ?? "");
            if (refuse != null) { res.Refused = true; res.Message = refuse; return res; }
            if (EjectHookForTest != null)
            {
                var h = EjectHookForTest(root) ?? new SafeEjectResultV154 { Ok = false };
                h.Root = root;
                if (string.IsNullOrEmpty(h.Message)) h.Message = h.Ok ? SuccessMessage(root) : FailMessage(root);
                return h;
            }
            string err1;
            if (Win32Eject(root, out err1)) { res.Ok = true; res.Method = "win32"; res.Message = SuccessMessage(root); return res; }
            string err2;
            if (ShellEject(root, out err2))
            {
                // Give Windows a moment to drop the volume, then confirm it is gone.
                for (int i = 0; i < 20 && Directory.Exists(root); i++) Thread.Sleep(100);
                if (!Directory.Exists(root)) { res.Ok = true; res.Method = "shell"; res.Message = SuccessMessage(root); return res; }
            }
            res.Ok = false;
            res.Message = FailMessage(root);
            return res;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr templ);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, uint inSize, IntPtr outBuf, uint outSize, out uint returned, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);

        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2;
        const uint OPEN_EXISTING = 3;
        const uint FSCTL_LOCK_VOLUME = 0x00090018;
        const uint FSCTL_DISMOUNT_VOLUME = 0x00090020;
        const uint IOCTL_STORAGE_MEDIA_REMOVAL = 0x002D4804;
        const uint IOCTL_STORAGE_EJECT_MEDIA = 0x002D4808;

        static bool Ioctl(IntPtr h, uint code, IntPtr inBuf, uint inSize)
        {
            uint ret;
            return DeviceIoControl(h, code, inBuf, inSize, IntPtr.Zero, 0, out ret, IntPtr.Zero);
        }

        static bool Win32Eject(string root, out string error)
        {
            error = "";
            string vol = @"\\.\" + root.Substring(0, 2);
            IntPtr h = CreateFile(vol, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) { error = "open failed " + Marshal.GetLastWin32Error(); return false; }
            try
            {
                bool locked = false;
                for (int i = 0; i < 10 && !locked; i++)
                {
                    locked = Ioctl(h, FSCTL_LOCK_VOLUME, IntPtr.Zero, 0);
                    if (!locked) Thread.Sleep(150);
                }
                if (!locked) { error = "lock failed " + Marshal.GetLastWin32Error(); return false; }
                if (!Ioctl(h, FSCTL_DISMOUNT_VOLUME, IntPtr.Zero, 0)) { error = "dismount failed " + Marshal.GetLastWin32Error(); return false; }
                IntPtr prevent = Marshal.AllocHGlobal(1);
                try
                {
                    Marshal.WriteByte(prevent, 0, 0);   // PREVENT_MEDIA_REMOVAL.PreventMediaRemoval = FALSE
                    Ioctl(h, IOCTL_STORAGE_MEDIA_REMOVAL, prevent, 1);
                }
                finally { Marshal.FreeHGlobal(prevent); }
                if (!Ioctl(h, IOCTL_STORAGE_EJECT_MEDIA, IntPtr.Zero, 0)) { error = "eject failed " + Marshal.GetLastWin32Error(); return false; }
                return true;
            }
            finally { CloseHandle(h); }
        }

        static bool ShellEject(string root, out string error)
        {
            error = "";
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                if (t == null) { error = "Shell.Application unavailable"; return false; }
                object shell = Activator.CreateInstance(t);
                object ns = t.InvokeMember("Namespace", BindingFlags.InvokeMethod, null, shell, new object[] { 17 });
                if (ns == null) { error = "This PC namespace unavailable"; return false; }
                object item = ns.GetType().InvokeMember("ParseName", BindingFlags.InvokeMethod, null, ns, new object[] { root });
                if (item == null) { error = "drive not found in shell"; return false; }
                item.GetType().InvokeMember("InvokeVerb", BindingFlags.InvokeMethod, null, item, new object[] { "Eject" });
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }
    }

    public partial class MainWindow
    {
        Button ejectSdBtnV154;
        StackPanel ejectGroupV154;
        bool ejectBusyV154;
        bool lastSdEjectedSafelyV154;
        ConnKindV1438 lastSeenConnKindV154 = ConnKindV1438.Unknown;
        string lastSdRootSeenV154 = "";

        public Button EjectSdButtonForTestV154 { get { return ejectSdBtnV154; } }
        public bool LastSdEjectedSafelyForTestV154 { get { return lastSdEjectedSafelyV154; } }
        public SafeEjectResultV154 LastEjectResultForTestV154 { get; private set; }
        public string StatusLineForTestV154 { get { return busyText != null ? busyText.Text : ""; } }
        public const string UnsafeSdRemovalTipV154 = "SD card disconnected — tip: use ⏏ Safely Eject SD Card (or Windows Safely Remove) before unplugging to help prevent Switch SD card corruption.";

        DockPanel connRowV156;
        Grid connTopRowV1514 = null;
        internal Grid ConnTopRowForTestV1514 { get { return connTopRowV1514; } }
        Grid connTopWrapV1514 = null;
        internal Grid ConnTopWrapForTestV1514 { get { return connTopWrapV1514; } }
        Panel connDetailsStackV1514;   // v1.5.14: right header status details stack holding the connection status on top
        internal Panel ConnDetailsStackForTestV1514 { get { return connDetailsStackV1514; } }
        internal string TitleRowWidthForTestV1514() { try { var t = headerTitleRowV1437; double cw = 0; foreach (UIElement c in (t as Panel).Children) { var f = c as FrameworkElement; cw += f.DesiredSize.Width + f.Margin.Left + f.Margin.Right; } var lc = VisualTreeHelper.GetParent(t) as FrameworkElement; return t.ActualWidth.ToString("0.#") + "/content=" + cw.ToString("0.#") + "/left=" + (lc != null ? lc.ActualWidth.ToString("0.#") : "-"); } catch (Exception ex) { return ex.Message; } }
        internal FrameworkElement ConnGroupForTestV1514 { get { return ejectGroupV154; } }
        internal FrameworkElement ConnRowForTestV156 { get { return connRowV156; } }

        // v1.5.6: the connection status label (+ Change Target) moves to a bottom row that spans the left + middle header columns,
        // next to the green status text. The right Support/GitHub/Discord column spans both rows, so the extra row fits inside the
        // height that column already needs and the header stays compact (<= 112px at 1366px) while long messages show in full.
        UIElement BuildHeaderWithConnRowV156(UIElement hsGrid)
        {
            try
            {
                var hs = hsGrid as Grid;
                if (hs == null) return hsGrid;
                if (ejectGroupV154 == null) InitEjectSdV154();
                if (ejectGroupV154 == null || busyText == null) return hsGrid;
                FrameworkElement rightCol = null, leftCol = null;
                foreach (UIElement c in hs.Children)
                {
                    int col = Grid.GetColumn(c);
                    if (col == 2) rightCol = c as FrameworkElement;
                    if (col == 0) leftCol = c as FrameworkElement;
                }
                var leftSp = busyText.Parent as Panel;
                if (rightCol == null || leftSp == null || !leftSp.Children.Contains(busyText)) return hsGrid;
                var parent = ejectGroupV154.Parent as Panel;
                if (parent != null) parent.Children.Remove(ejectGroupV154);
                // v1.5.14: the SD card / connection status group (label + Change Target) sits at the TOP of the right header
                // status details, above Smash heartbeat, firmware, SSBU and app version. It is overlaid in the header grid
                // (columns 0-1, top-right) instead of being a child of the narrow details column, so on narrow windows it can
                // extend left into the free space beside the title and wrap onto fewer lines. The details get a top margin
                // equal to the group's height so nothing overlaps.
                var infoWrapV1514 = parent;   // v1.7.53: info panel is a StackPanel now, not WrapPanel
                if (infoWrapV1514 != null)
                {
                    connDetailsStackV1514 = infoWrapV1514;
                    ejectGroupV154.HorizontalAlignment = HorizontalAlignment.Right;
                    ejectGroupV154.VerticalAlignment = VerticalAlignment.Top;
                    ejectGroupV154.Margin = new Thickness(0, 0, 16, 0);
                    Grid.SetRow(ejectGroupV154, 0);
                    Grid.SetColumn(ejectGroupV154, 0);
                    Grid.SetColumnSpan(ejectGroupV154, 2);
                    System.Windows.Controls.Panel.SetZIndex(ejectGroupV154, 5);
                    hs.Children.Add(ejectGroupV154);
                    hs.LayoutUpdated += delegate
                    {
                        try
                        {
                            double detailsW = infoWrapV1514.ActualWidth;
                            double ext = 0;
                            var lc = leftCol as FrameworkElement;
                            if (lc != null && headerTitleRowV1437 != null)
                            {
                                double titleContentW = 0;
                                var trp = headerTitleRowV1437 as Panel;
                                if (trp != null) foreach (UIElement tc in trp.Children) { var tf = tc as FrameworkElement; if (tf != null && tf.Visibility != Visibility.Collapsed) titleContentW += tf.DesiredSize.Width + tf.Margin.Left + tf.Margin.Right; }
                                else titleContentW = headerTitleRowV1437.DesiredSize.Width;
                                titleContentW += headerTitleRowV1437.Margin.Left + headerTitleRowV1437.Margin.Right;
                                ext = lc.ActualWidth - titleContentW - 24;
                                if (ext < 0) ext = 0;
                            }
                            double w = detailsW + ext - 16;
                            if (w > 40 && (double.IsNaN(ejectGroupV154.MaxWidth) || Math.Abs(ejectGroupV154.MaxWidth - w) > 0.5)) ejectGroupV154.MaxWidth = w;
                            AlignConnStatusLeftV171(detailsW);   // v1.7.1: bullet starts at the left edge of the lines below
                            // narrow details column: smaller connection text so the full message wraps onto fewer, shorter lines
                            double wantFont = w < 300 ? 9.0 : 13;
                            if (linkText != null && Math.Abs(linkText.FontSize - wantFont) > 0.1) linkText.FontSize = wantFont;
                            double gh = Math.Max(0, ejectGroupV154.ActualHeight + ejectGroupV154.Margin.Top + 2);   // v1.7.58: clear of connection label (v1.7.56 -6 overlapped)
                            var m = infoWrapV1514.Margin;
                            if (gh > 4 && Math.Abs(m.Top - gh) > 0.5) infoWrapV1514.Margin = new Thickness(m.Left, gh, m.Right, m.Bottom);
                        }
                        catch { }
                    };
                }
                if (connDetailsStackV1514 == null)
                {
                hs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                hs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRowSpan(rightCol, 2);
                }
                if (connDetailsStackV1514 == null) leftSp.Children.Remove(busyText);   // v1.5.14: busy/status text stays below Push Updates
                busyText.VerticalAlignment = VerticalAlignment.Center;
                connRowV156 = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 1, 0, 0) };
                if (connDetailsStackV1514 == null)
                {
                    ejectGroupV154.HorizontalAlignment = HorizontalAlignment.Right;
                    ejectGroupV154.VerticalAlignment = VerticalAlignment.Center;
                    ejectGroupV154.Margin = new Thickness(12, 0, 16, 0);
                    DockPanel.SetDock(ejectGroupV154, Dock.Right);
                    connRowV156.Children.Add(ejectGroupV154);
                }
                if (connDetailsStackV1514 == null) connRowV156.Children.Add(busyText);
                if (connDetailsStackV1514 == null) Grid.SetRow(connRowV156, 1);
                Grid.SetColumn(connRowV156, 0);
                Grid.SetColumnSpan(connRowV156, 2);
                if (connDetailsStackV1514 == null) hs.Children.Add(connRowV156);
                return hs;
            }
            catch { return hsGrid; }
        }

        // v1.7.1: the top-right connected status line used to be right-aligned, so a short "● ... connected" label started to the
        // right of the left edge of the details lines below it. The connection group is now given exactly the details stack width
        // (it stays right-aligned, so its right edge is unchanged) and the marquee viewport inside it is left-aligned, so the
        // bullet starts on the left aligned with the lines below. The marquee still limits its viewport to the available width,
        // so long status text keeps scrolling sideways exactly as before.
        internal void AlignConnStatusLeftV171(double detailsW)
        {
            try
            {
                if (ejectGroupV154 == null || linkText == null || detailsW <= 40) return;
                if (double.IsNaN(ejectGroupV154.Width) || Math.Abs(ejectGroupV154.Width - detailsW) > 0.5) ejectGroupV154.Width = detailsW;
                var host = HeaderTextHostV166(linkText);
                if (host != null && host.HorizontalAlignment != HorizontalAlignment.Left) host.HorizontalAlignment = HorizontalAlignment.Left;
                if (linkText.HorizontalAlignment != HorizontalAlignment.Left) linkText.HorizontalAlignment = HorizontalAlignment.Left;
                if (linkText.TextAlignment != TextAlignment.Left) linkText.TextAlignment = TextAlignment.Left;
            }
            catch { }
        }

        internal void InitEjectSdV154()
        {
            try
            {
                if (linkText == null || ejectSdBtnV154 != null) return;
                if (startUnmoddedBtn == null) return;   // v1.5.5: the button lives to the right of the Offline Push / Start from Unmodded stack
                var panel = linkText.Parent as Panel;
                if (panel == null) return;
                ejectSdBtnV154 = new Button
                {
                    // v1.5.5: big, tall "⏏ Safely Eject SD Card" button to the right of the Offline Push / Start from Unmodded stack.
                    Content = "⏏ Safely Eject SD Card",
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Padding = new Thickness(18, 4, 18, 4),
                    MinWidth = 150,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Foreground = Brushes.White,
                    Background = EjectGreenV155,
                    BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Visibility = Visibility.Visible,   // v1.5.5: always visible; grayed out + disabled when no SD card / busy
                    ToolTip = "Safely eject the Switch SD card (Windows safe removal) before unplugging it or closing USB Tools in Hekate."
                };
                ejectSdBtnV154.Template = MakeEjectTemplateV155();
                ToolTipService.SetShowOnDisabled(ejectSdBtnV154, true);
                ejectSdBtnV154.Click += (s, e) =>
                {
                    if (IsSdWriteBusyV1510 && !ejectBusyV154)
                    {
                        var r = MessageBox.Show(this,
                            "An operation is still running and may be writing to the SD card.\n\nTry a Windows safe eject anyway? Windows will refuse while files are open, and if it succeeds the running operation will fail.",
                            "Safely Eject?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                        if (r != MessageBoxResult.Yes) return;
                        StartEjectSdV154(true);
                    }
                    else StartEjectSdV154();
                };
                // Group the label and the button in one horizontal, right-aligned row so the WrapPanel never wraps the
                // button onto its own line (which would grow the header at narrow widths such as 1040px).
                int idx = panel.Children.IndexOf(linkText);
                panel.Children.RemoveAt(idx);
                linkText.Margin = new Thickness(0);
                var group = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 16, 0) };
                group.Children.Add(linkText);
                panel.Children.Insert(idx, group);
                ejectGroupV154 = group;
                // v1.5.5: place the tall button directly to the right of the Offline Push (top) / Start from Unmodded (bottom) stack.
                var sideCol = startUnmoddedBtn.Parent as StackPanel;
                var pushRowP = sideCol != null ? sideCol.Parent as StackPanel : null;
                if (pushRowP == null) return;
                int si = pushRowP.Children.IndexOf(sideCol);
                // v1.7.42: eject on top, SD Card Options directly under it.
                sdOptionsBtnV1742 = new Button
                {
                    Content = "SD Card Options ▾", FontSize = 11, FontWeight = FontWeights.SemiBold,
                    Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(8, 1, 0, 0), Height = 17,
                    Foreground = Brushes.White, Background = Panel2,
                    BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "SD card tools: guided SD-to-SD migration, format details, open SD card, fix archive bits, health check, storage cleanup."
                };
                sdOptionsBtnV1742.Click += (s, e) => ShowSdCardOptionsMenuV1742();
                var ejectStackV1742 = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Top };
                ejectStackV1742.Children.Add(ejectSdBtnV154);
                ejectStackV1742.Children.Add(sdOptionsBtnV1742);
                pushRowP.Children.Insert(si + 1, ejectStackV1742);
                // v1.7.46: eject keeps its original size (height of the Offline/Start stack beside it);
                // SD Card Options is a normal button under it and must not resize any other button.
                Action syncEjectHeightV1746 = () =>
                {
                    double h = sideCol.ActualHeight;
                    if (h > 0)
                    {
                        ejectSdBtnV154.Height = h;
                        if (pushBtn != null) { pushBtn.VerticalAlignment = VerticalAlignment.Top; pushBtn.Height = h; }
                    }
                };
                sideCol.SizeChanged += (s2, e2) => syncEjectHeightV1746();
                syncEjectHeightV1746();
                ejectPlacedV155 = true;
                UpdateEjectSdButtonV154();
            }
            catch { }
        }

        string ActiveSdRootV154()
        {
            string root = connCoreV1438 != null ? connCoreV1438.SdRoot : "";
            if (string.IsNullOrEmpty(root)) root = connSdRootV1438;
            return root ?? "";
        }

        bool ejectPlacedV155;
        Button sdOptionsBtnV1742;
        public Button SdOptionsButtonForTestV1742 { get { return sdOptionsBtnV1742; } }

        // v1.7.42: SD Card Options context menu (moved out of Tools).
        internal void ShowSdCardOptionsMenuV1742()
        {
            bool hasSd = ToolSdRootV1514().Length > 0;
            var cm = new ContextMenu();
            Action<string, Action, bool> add = (label, act, enabled) => { var mi = new MenuItem { Header = label, IsEnabled = enabled }; mi.Click += (s, e) => act(); cm.Items.Add(mi); };
            add("Guided SD-to-SD Migration Assistant…", () => ShowToolWindowV1514(BuildSdMigrationDialogV160()), true);
            add("SD Format / Format Details…", () => OpenSdFormatV1742(), true);   // v1.7.49: dialog handles WiFi/other drives
            add("Open SD Card", () => OpenSwitchSdCard(), (SwitchConnectedV1510 && !isSwitchDisconnectedV152) || SdFormatDialogV1742.RemovableDrivesV1749().Count > 0);   // v1.7.49
            add("Fix SD Archive Bits", () => StartFixArchiveBitsV159(), hasSd);
            add("SD Health Check…", () => ShowToolWindowV1514(BuildHealthDialogV1514()), hasSd);
            add("SD Storage & Cleanup…", () => ShowToolWindowV1514(BuildStorageDialogV1514()), hasSd);
            if (sdOptionsBtnV1742 != null) { cm.PlacementTarget = sdOptionsBtnV1742; cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; }
            cm.IsOpen = true;
        }
        static readonly Brush EjectGreenV155 = new SolidColorBrush(Color.FromRgb(0x2E, 0xB8, 0x6B));
        static readonly Brush EjectGrayBgV155 = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38));
        static readonly Brush EjectGrayFgV155 = new SolidColorBrush(Color.FromRgb(0x7A, 0x80, 0x8C));
        public bool EjectButtonPlacedForTestV155 { get { return ejectPlacedV155; } }

        // Custom template so a disabled button shows the muted grey background we set (the default Windows template ignores it).
        static ControlTemplate MakeEjectTemplateV155()
        {
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = bd };
            t.Seal();
            return t;
        }

        internal static ControlTemplate MakeEjectTemplateSharedV155() { return MakeEjectTemplateV155(); }

        internal void UpdateEjectSdButtonV154()
        {
            if (ejectSdBtnV154 == null) InitEjectSdV154();   // header is built after the constructor calls Init
            if (ejectSdBtnV154 == null) return;
            bool sd = connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd;
            if (ejectGroupV154 != null && targetSwitchBtnV151 != null && !ejectGroupV154.Children.Contains(targetSwitchBtnV151))
            {
                var tp = targetSwitchBtnV151.Parent as Panel;
                if (tp != null) tp.Children.Remove(targetSwitchBtnV151);
                ejectGroupV154.Children.Add(targetSwitchBtnV151);
            }
            // v1.5.5: always visible in its header slot; green + enabled only while an SD card is connected and nothing is running.
            ejectSdBtnV154.Visibility = Visibility.Visible;
            bool writeBusyV1510 = IsSdWriteBusyV1510;   // v1.5.10: read-only refreshes / update checks never make the eject button red
            bool active = sd && !writeBusyV1510;
            // v1.7.12: red/busy state stays clickable ("Safely Eject?" line) so a long operation
            // can still be ended with a Windows safe removal, which refuses if files are open.
            ejectSdBtnV154.IsEnabled = sd;
            // v1.5.6: 3 states - green (SD + idle), red warning (SD + busy), gray (no SD card).
            bool busyNow0 = writeBusyV1510;
            bool redState = sd && busyNow0;
            ejectSdBtnV154.Background = active ? EjectGreenV155 : (redState ? EjectRedV156 : EjectGrayBgV155);
            ejectSdBtnV154.Foreground = (active || redState) ? Brushes.White : EjectGrayFgV155;
            ejectSdBtnV154.Cursor = sd ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
            // v1.5.6: while an SD card is connected and an operation is running, show a visible amber "do not unplug" warning.
            bool busyNow = writeBusyV1510;
            bool warn = sd && busyNow;
            if (warn)
            {
                if (!ejectBusyWarnV156)
                {
                    ejectBusyWarnV156 = true;
                    ejectNormalTipV156 = ejectSdBtnV154.ToolTip;
                    var stack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
                    stack.Children.Add(new TextBlock
                    {
                        Text = EjectBusyWarningV156,
                        TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center,
                        FontSize = 11.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White,
                        MaxWidth = Math.Max(120, ejectSdBtnV154.ActualWidth - 16)
                    });
                    stack.Children.Add(new TextBlock
                    {
                        Text = "Safely Eject?",
                        TextAlignment = TextAlignment.Center,
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White,
                        TextDecorations = System.Windows.TextDecorations.Underline
                    });
                    ejectSdBtnV154.Content = stack;
                    ejectSdBtnV154.ToolTip = EjectBusyTipV156;
                }
                ejectSdBtnV154.Foreground = Brushes.White;
            }
            else if (ejectBusyWarnV156)
            {
                ejectBusyWarnV156 = false;
                ejectSdBtnV154.Content = EjectNormalLabelV156;
                ejectSdBtnV154.ToolTip = ejectNormalTipV156 ?? EjectNormalTipV156;
            }
        }

        bool ejectBusyWarnV156;
        object ejectNormalTipV156;
        const string EjectNormalLabelV156 = "\u23cf Safely Eject SD Card";
        const string EjectNormalTipV156 = "Safely eject the Switch SD card (Windows safe removal) before unplugging it or closing USB Tools in Hekate.";
        public const string EjectBusyWarningV156 = "⚠ Busy — Do Not Unplug";
        public const string EjectBusyTipV156 = "Operation in progress — do not unplug your Switch or SD card until it finishes. Click Safely Eject? to try a Windows safe removal anyway; it will refuse while files are open.";
        static readonly Brush EjectRedV156 = new SolidColorBrush(Color.FromRgb(0xC9, 0x3B, 0x3B));
        static readonly Brush EjectWarnFgV156 = new SolidColorBrush(Color.FromRgb(0xF5, 0xB8, 0x3D));
        public bool EjectBusyWarningShownForTestV156 { get { return ejectBusyWarnV156 && EjectButtonTextForTestV156.IndexOf(EjectBusyWarningV156, StringComparison.Ordinal) >= 0; } }
        public string EjectButtonTextForTestV156 { get { if (ejectSdBtnV154 == null) return ""; var tb = ejectSdBtnV154.Content as TextBlock; if (tb != null) return tb.Text; var sp = ejectSdBtnV154.Content as StackPanel; if (sp != null) return string.Join(" ", sp.Children.OfType<TextBlock>().Select(x => x.Text).ToArray()); return Convert.ToString(ejectSdBtnV154.Content); } }

        // Called whenever the connection monitor updates the header: tracks SD -> Offline / Wi-Fi transitions.
        internal void NoteConnUiStateForEjectV154()
        {
            UpdateExfatBannerV159();   // v1.5.9
            UpdateFixArchiveButtonV159();
            ApplyBusyButtonStatesV1435();   // v1.5.10: re-evaluate toolbar (incl. offline gray-out) on connection changes
            try
            {
                if (connCoreV1438 == null) return;
                if (ejectSdBtnV154 == null) InitEjectSdV154();
                var now = connCoreV1438.State;
                var prev = lastSeenConnKindV154;
                if (now == ConnKindV1438.Sd)
                {
                    string r = ActiveSdRootV154();
                    if (prev != ConnKindV1438.Sd) lastSdEjectedSafelyV154 = false;   // a (re)inserted card starts fresh
                    if (!string.IsNullOrEmpty(r)) lastSdRootSeenV154 = r;
                }
                else if (prev == ConnKindV1438.Sd && (now == ConnKindV1438.Offline || now == ConnKindV1438.Ftp))
                {
                    if (lastSdEjectedSafelyV154)
                    {
                        string root = SafeEjectSdV154.NormalizeRoot(lastSdRootSeenV154);
                        if (busyText != null && !busy) { busyText.Text = "✓ Safely ejected " + (root.Length > 0 ? root : "SD card") + " — safe to unplug or close USB Tools in Hekate."; busyText.Foreground = Green; }
                    }
                    else
                    {
                        if (busyText != null && !busy) { busyText.Text = UnsafeSdRemovalTipV154; busyText.Foreground = Amber; }
                        if (disconnectedListSubV152 != null && now == ConnKindV1438.Offline) disconnectedListSubV152.Text = UnsafeSdRemovalTipV154;
                    }
                }
                lastSeenConnKindV154 = now;
                UpdateEjectSdButtonV154();
            }
            catch { }
        }

        // v1.5.5: the wizard's Step 4 Safely Eject succeeded; treat the coming SD disconnect as a safe eject.
        internal void MarkSdEjectedSafelyV155(string root)
        {
            lastSdEjectedSafelyV154 = true;
            if (!string.IsNullOrEmpty(root)) lastSdRootSeenV154 = root;
            if (connCoreV1438 != null && connCoreV1438.State == ConnKindV1438.Sd) lastSeenConnKindV154 = ConnKindV1438.Sd;
            try { RequestConnCheckV1438(true); } catch { }
        }

        // v1.5.10: true only while something is actually writing to / transferring with the SD card or Switch.
        public bool IsSdWriteBusyForTestV1510 { get { return IsSdWriteBusyV1510; } }
        internal bool IsSdWriteBusyV1510 { get { return (busy && !scanLoading && !readOnlyBusyV168) || externalWriteV1435 || ejectBusyV154; } }   // v1.6.8: read-only script operations (Ping, Publish status, dry run) never count as SD writes

        internal void StartEjectSdV154(bool forceWhileBusyV1712 = false)
        {
            if (ejectBusyV154) return;
            if (connCoreV1438 == null || connCoreV1438.State != ConnKindV1438.Sd) return;
            if (IsSdWriteBusyV1510 && !forceWhileBusyV1712) return;   // v1.5.10; v1.7.12: confirmed "Safely Eject?" overrides
            string root = ActiveSdRootV154();
            ejectBusyV154 = true;
            UpdateSleepGuardV159();   // v1.5.9
            UpdateFixArchiveButtonV159();
            UpdateEjectSdButtonV154();
            if (busyText != null) { busyText.Text = "Safely ejecting " + root + "…"; busyText.Foreground = Amber; }
            Task.Factory.StartNew(() =>
            {
                SafeEjectResultV154 res;
                try { res = SafeEjectSdV154.Eject(root); }
                catch (Exception ex) { res = new SafeEjectResultV154 { Ok = false, Root = root, Message = "Could not safely eject " + root + " — " + ex.Message }; }
                Dispatcher.BeginInvoke(new Action(() => FinishEjectSdV154(res)));
            });
        }

        // Synchronous path for self-tests (uses the eject hook).
        public SafeEjectResultV154 EjectSdSyncForTestV154()
        {
            string root = ActiveSdRootV154();
            SafeEjectResultV154 res;
            try { res = SafeEjectSdV154.Eject(root); } catch (Exception ex) { res = new SafeEjectResultV154 { Ok = false, Root = root, Message = ex.Message }; }
            FinishEjectSdV154(res);
            return res;
        }

        void FinishEjectSdV154(SafeEjectResultV154 res)
        {
            ejectBusyV154 = false;
            UpdateSleepGuardV159();   // v1.5.9
            UpdateFixArchiveButtonV159();
            LastEjectResultForTestV154 = res;
            if (res != null && res.Ok)
            {
                lastSdEjectedSafelyV154 = true;
                string root = string.IsNullOrEmpty(res.Root) ? "SD card" : res.Root;
                if (connCoreV1438.State == ConnKindV1438.Sd)
                {
                    // Flip the header right away: Wi-Fi fallback if the Switch answers over FTP, otherwise Offline.
                    bool ftp = false;
                    try
                    {
                        var pr = ProbeConnectionV1438(ConnKindV1438.Ftp, "", connCoreV1438.FtpEndpoint, lastKnownIp);
                        ftp = pr != null && pr.FtpTargetKnown && pr.FtpReachable;
                        if (ftp) connCoreV1438.NoteFtp(pr.FtpEndpoint);
                    }
                    catch { ftp = false; }
                    if (!ftp) connCoreV1438.NoteOffline();
                    lastSeenConnKindV154 = ConnKindV1438.Sd;   // let the transition handler write the safe-eject confirmation
                    ApplyConnMonitorUiV1438(null);
                }
                if (busyText != null) { busyText.Text = "✓ " + SafeEjectSdV154.SuccessMessage(root); busyText.Foreground = Green; }
                try { AppendLog("Eject SD: " + SafeEjectSdV154.SuccessMessage(root)); } catch { }
            }
            else
            {
                string msg = res != null && !string.IsNullOrEmpty(res.Message) ? res.Message : SafeEjectSdV154.FailMessage(ActiveSdRootV154());
                if (busyText != null) { busyText.Text = msg; busyText.Foreground = Amber; }
                try { AppendLog("Eject SD: " + msg); } catch { }
            }
            UpdateEjectSdButtonV154();
            RefreshSdFreeIndicatorV161();   // v1.6.1: clear SD free-space readout right after a safe eject
        }
    }
}
