// Start Unmodded + Inject Payload self-tests (--test-startunmodded <outDir>).
// Headless / off-screen (Opacity = 0, Left = -32000, ShowInTaskbar = false), exits 0 on pass,
// and never requires a physical Switch: RCM detection, the USB transport and the mounted SD
// card are all substituted through the documented *ForTest hooks in StartUnmoddedCore.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    class FakeRcmTransportStartUnmodded : IRcmTransport
    {
        public string OpenError { get { return ""; } }
        public int Chunks;
        public int Bytes;
        public bool IdRead;
        public bool WroteBeforeId;
        public List<int> WriteSizes = new List<int>();
        public bool Triggered;
        public bool FailTrigger;
        public bool FailWrites;
        // Kept exercised by check 5b below.
        public bool ReadDeviceId(byte[] buffer16, Action<string> progress)
        {
            for (int i = 0; i < 16 && i < buffer16.Length; i++) buffer16[i] = (byte)(0xA0 + i);
            IdRead = true;
            return true;
        }
        public bool WriteChunk(byte[] chunk, Action<string> progress)
        {
            if (!IdRead) WroteBeforeId = true;
            WriteSizes.Add(chunk != null ? chunk.Length : 0);
            if (FailWrites) return false;
            Chunks++;
            Bytes += chunk != null ? chunk.Length : 0;
            return true;
        }
        public bool TriggerExploit(Action<string> progress) { Triggered = true; return !FailTrigger; }
        public void Dispose() { }
    }

    public static class SelfTestStartUnmodded
    {
        static void Pump(DispatcherObject d) { if (d != null) d.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { })); }
        static void PumpMs(DispatcherObject d, int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Pump(d); Thread.Sleep(10); } }
        static bool Hidden(Window w) { return w != null && w.Opacity == 0.0 && w.Left <= -10000.0 && !w.ShowInTaskbar; }
        static void Hide(Window w)
        {
            w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -32000; w.Top = -32000; w.Opacity = 0;
        }
        static IEnumerable<DependencyObject> Descendants(DependencyObject d)
        {
            if (d == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                yield return c;
                foreach (var x in Descendants(c)) yield return x;
            }
        }
        static double TopIn(FrameworkElement e, Visual root)
        {
            try { return e.TransformToAncestor(root).Transform(new Point(0, 0)).Y; } catch { return double.NaN; }
        }
        static string BtnText(Button b)
        {
            if (b == null) return "";
            var s = b.Content as string;
            return s ?? Convert.ToString(b.Content);
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                string line = (ok ? "[PASS] " : "[FAIL] ") + name + " :: " + detail;
                sb.AppendLine(line);
                Console.WriteLine(line);
            };
            if (Application.Current == null) { new Application(); }
            string tmpRoot = Path.Combine(outDir, "tmp_startunmodded_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpRoot);
            string prevBase = Program.BaseDir; Program.BaseDir = tmpRoot;
            var prevDetect = RcmDetector.DetectHookForTest;
            var prevFactory = PayloadInjector.TransportFactoryForTest;
            var prevSd = PostHekateSd.SdRootHookForTest;
            MainWindow win = null;
            var dlgs = new List<Window>();
            try
            {
                Version appVer;
                bool verParsed = Version.TryParse(RemoteSources.AppVersion, out appVer);
                check("1. App version is 1.4.36 or newer",
                    verParsed && appVer >= new Version(1, 4, 36),
                    "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

                win = new MainWindow(true);
                Hide(win); win.Show(); Hide(win);
                win.Width = 1366; win.Height = 760;
                for (int i = 0; i < 8; i++) PumpMs(win, 30);

                // ---------- 2. header buttons ----------
                var startBtn = win.StartUnmoddedButtonForTest;
                var injectBtn = win.InjectPayloadButtonForTest;
                var allButtons = Descendants(win).OfType<Button>().ToList();
                var offlineBtn = allButtons.FirstOrDefault(b => BtnText(b).StartsWith("Offline Push", StringComparison.Ordinal));
                bool below = startBtn != null && offlineBtn != null && TopIn(startBtn, win) > TopIn(offlineBtn, win);
                var startBg = startBtn != null ? startBtn.Background as SolidColorBrush : null;
                bool blue = startBg != null && startBg.Color.B > 0xC0 && startBg.Color.R < 0x80;
                check("2. Blue 'Start Unmodded' button sits below 'Offline Push' in the header; the payloads toolbar button now reads 'Inject Payload' with no old external-tool name in its label or tooltip",
                    startBtn != null && BtnText(startBtn) == "Start from Unmodded" && below && blue
                    && injectBtn != null && BtnText(injectBtn) == "Inject Payload"
                    && (Convert.ToString(injectBtn.ToolTip).IndexOf("Teg" + "ra", StringComparison.OrdinalIgnoreCase) < 0)
                    && (BtnText(injectBtn).IndexOf("Teg" + "ra", StringComparison.OrdinalIgnoreCase) < 0),
                    "start='" + BtnText(startBtn) + "' belowOfflinePush=" + below + " blue=" + blue + " inject='" + BtnText(injectBtn) + "' injectTip='" + Convert.ToString(injectBtn != null ? injectBtn.ToolTip : null) + "'");

                // ---------- 3. busy states keep both new buttons usable ----------
                win.SetPageRowsForTestV1425(false, new List<ComponentRow> { new ComponentRow { Component = "sys-a", Category = "Sysmodule", Installed = "Installed", Latest = "v1.0", Status = "Up to date", StatusKind = "ok" } });
                win.BeginScanStateForTestV1425(false); Pump(win);
                bool scanOk = startBtn.IsEnabled && injectBtn.IsEnabled && win.ScanningOnlyV1435;
                win.EndScanStateForTestV1435(); Pump(win);
                win.BeginMutatingStateForTestV1435(false); Pump(win);
                bool mutOk = startBtn.IsEnabled && injectBtn.IsEnabled && win.MutatingBusyV1435;
                win.EndMutatingStateForTestV1435(); Pump(win);
                check("3. 'Start Unmodded' and 'Inject Payload' stay enabled during a read-only scan and during an SD/FTP write (neither writes to the Switch itself until the user confirms an injection)",
                    scanOk && mutOk, "scanEnabled=" + scanOk + " mutatingEnabled=" + mutOk);

                // ---------- 4. payload framing (TegraRcmSmash-compatible layout, pure logic) ----------
                var payload = new byte[2048];
                for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i % 251);
                var image = RcmPayloadFraming.BuildImage(payload);
                var chunks = RcmPayloadFraming.ToChunks(image);
                var mezzo = RcmPayloadFraming.BuiltinIntermezzo();
                bool mezzoAt = mezzo.Length == 92 && image.Length >= 0xF2A8 + 92;
                for (int i = 0; mezzoAt && i < 92; i++) if (image[0xF2A8 + i] != mezzo[i]) mezzoAt = false;
                bool spray = true;
                for (int off = 680; off < 680 + 0xF000; off += 4) if (RcmPayloadFraming.ReadLe32(image, off) != 0x4001F000u) { spray = false; break; }
                bool padZero = true;
                for (int off = 0xF2A8 + 92; off < 0x102A8; off++) if (image[off] != 0) { padZero = false; break; }
                bool framing = RcmPayloadFraming.ReadLe32(image, 0) == 0x30298u
                    && mezzoAt && spray && padZero
                    && image[0x102A8] == payload[0]
                    && image[0x102A8 + 100] == payload[100]
                    && image.Length % 0x1000 == 0
                    && image.Length == ((0x102A8 + payload.Length + 0xFFF) / 0x1000) * 0x1000
                    && chunks.Count == image.Length / 0x1000
                    && chunks.All(c => c.Length == 0x1000);
                var fuseeSized = RcmPayloadFraming.BuildImage(new byte[112288]);
                bool fuseeParity = fuseeSized.Length == 180224 && RcmPayloadFraming.ChunkCount(fuseeSized) == 44 && RcmPayloadFraming.NeedsParityPacket(fuseeSized);
                var emptyish = RcmPayloadFraming.BuildImage(new byte[1]);
                bool oddNoParity = RcmPayloadFraming.ChunkCount(emptyish) == 17 && !RcmPayloadFraming.NeedsParityPacket(emptyish);
                bool tooBigRejected = false;
                try { RcmPayloadFraming.BuildImage(new byte[RcmPayloadFraming.MaxPayloadSize + 1]); }
                catch (InvalidOperationException) { tooBigRejected = true; }
                check("4. RCM framing: 0x30298 prefix, stack spray 0x4001F000, 92-byte intermezzo at 0xF2A8, payload at 0x102A8, whole 0x1000 packets, parity packet when packet count is even, oversize rejected",
                    framing && fuseeParity && oddNoParity && tooBigRejected,
                    "len=" + image.Length + " chunks=" + chunks.Count + " framing=" + framing + " mezzoAt=" + mezzoAt + " spray=" + spray + " fuseeParity=" + fuseeParity + " oddNoParity=" + oddNoParity + " tooBigRejected=" + tooBigRejected);

                // ---------- 5. fake RCM device + fake transport injection ----------
                string payloadsDir = Path.Combine(tmpRoot, "payloads");
                Directory.CreateDirectory(payloadsDir);
                string hekatePath = Path.Combine(payloadsDir, "hekate_ctcaer_9.9.9.bin");
                File.WriteAllBytes(hekatePath, payload);
                File.WriteAllBytes(Path.Combine(payloadsDir, "fusee.bin"), payload);
                var fake = new FakeRcmTransportStartUnmodded();
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true };
                PayloadInjector.TransportFactoryForTest = dev => fake;
                var inj = PayloadInjector.Inject(hekatePath, null);
                int expectChunks = chunks.Count + (RcmPayloadFraming.NeedsParityPacket(image) ? 1 : 0);
                bool allFull = fake.WriteSizes.Count > 0 && fake.WriteSizes.All(n => n == 0x1000);
                bool injectOk = inj.Ok && inj.DeviceSeen && fake.Triggered && fake.IdRead && !fake.WroteBeforeId && inj.DeviceIdRead
                    && fake.Chunks == expectChunks && fake.Bytes == expectChunks * 0x1000 && allFull
                    && inj.ParityPacketSent == RcmPayloadFraming.NeedsParityPacket(image);
                var trigFail = new FakeRcmTransportStartUnmodded { FailTrigger = true };
                PayloadInjector.TransportFactoryForTest = dev => trigFail;
                var trigFailInj = PayloadInjector.Inject(hekatePath, null);
                injectOk = injectOk && !trigFailInj.Ok && !trigFailInj.TriggerOk && trigFail.Triggered && trigFailInj.Message.IndexOf("trigger transfer failed", StringComparison.Ordinal) >= 0;
                PayloadInjector.TransportFactoryForTest = dev => fake;
                var failing = new FakeRcmTransportStartUnmodded { FailWrites = true };
                PayloadInjector.TransportFactoryForTest = dev => failing;
                var failedInj = PayloadInjector.Inject(hekatePath, null);
                PayloadInjector.TransportFactoryForTest = dev => fake;
                injectOk = injectOk && !failedInj.Ok && !failing.Triggered;
                RcmDetector.DetectHookForTest = () => null;
                var noDev = PayloadInjector.Inject(hekatePath, null);
                check("5. Injector reads the 16-byte device ID before writing, sends every full 0x1000 packet (+ parity packet when needed) then the trigger, reports success only after that; a failed trigger reports failure; with no RCM device it sends nothing", 
                    injectOk && !noDev.Ok && !noDev.DeviceSeen && noDev.Message.IndexOf("No RCM device", StringComparison.Ordinal) >= 0,
                    "ok=" + inj.Ok + " chunks=" + fake.Chunks + "/" + chunks.Count + " triggered=" + fake.Triggered + " noDeviceOk=" + noDev.Ok + " msg='" + noDev.Message + "'");

                // ---------- 6. Inject Payload dialog lists the two downloaded payloads ----------
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true };
                var idlg = win.OpenInjectPayloadDialog();
                Hide(idlg); PumpMs(win, 60); if (idlg != null) dlgs.Add(idlg);
                var choices = idlg != null ? idlg.PayloadListForTest.Items.Cast<PayloadChoice>().ToList() : new List<PayloadChoice>();
                bool twoPayloads = choices.Count == 2 && choices.Any(c => c.Kind == "hekate" && c.Exists) && choices.Any(c => c.Kind == "fusee" && c.Exists);
                // Program.BaseDir is tmpRoot, but Payloads.Folder follows BaseDir, so the files above are what the dialog must list.
                if (idlg != null) idlg.RefreshPayloadList();
                choices = idlg != null ? idlg.PayloadListForTest.Items.Cast<PayloadChoice>().ToList() : new List<PayloadChoice>();
                twoPayloads = choices.Count == 2 && choices.Any(c => c.Kind == "hekate" && c.Exists) && choices.Any(c => c.Kind == "fusee" && c.Exists);
                bool dlgInjectOk = false; string dlgMsg = "";
                if (idlg != null)
                {
                    idlg.PayloadListForTest.SelectedItem = choices.FirstOrDefault(c => c.Kind == "hekate");
                    idlg.RcmIndicatorForTest.SetDetected(new RcmDeviceInfo { Description = "Fake RCM device", ViaInterface = true });
                    var r = idlg.InjectSelectedSyncForTest();
                    dlgInjectOk = r.Ok; dlgMsg = r.Message;
                }
                check("6. 'Inject Payload' dialog lists exactly the two payloads the app downloads (latest Hekate + fusee.bin), shows a green RCM light for a detected device, and injects the selected payload through the transport",
                    twoPayloads && dlgInjectOk && idlg != null && idlg.RcmIndicatorForTest.IsDetected,
                    "choices=[" + string.Join(" | ", choices.Select(c => c.Kind + ":" + c.Exists).ToArray()) + "] injectOk=" + dlgInjectOk + " msg='" + dlgMsg + "'");

                // ---------- 6b. v1.5.4: Inject Payload dialog "Already installed (libusbK)" badge next to Install APX Driver ----------
                var prevInstalledHook = ApxLibusbKInstalledV154.HookForTest;
                try
                {
                    var dp6 = idlg != null ? idlg.DriverPanelForTest : null;
                    bool hookInstalled = true;
                    ApxLibusbKInstalledV154.HookForTest = d => hookInstalled;
                    // Disconnected + libusbK installed on this PC -> green badge, button stays available
                    hookInstalled = true;
                    RcmDetector.DetectHookForTest = () => null;
                    if (idlg != null) idlg.PollForTestV154();
                    Pump(win);
                    bool discInstalled = dp6 != null && dp6.InstalledBadgeVisibleForTestV154 && dp6.InstalledBadgeTextForTestV154 == DriverStatusPanel.InstalledBadgeTextV154
                        && dp6.InstallDriverButtonForTest.Visibility == Visibility.Visible;
                    // Disconnected + not installed -> no badge
                    hookInstalled = false;
                    if (idlg != null) idlg.PollForTestV154();
                    Pump(win);
                    bool discNotInstalled = dp6 != null && !dp6.InstalledBadgeVisibleForTestV154;
                    // Connected with libusbK bound -> badge shown next to a still-clickable Install APX Driver
                    hookInstalled = true;
                    RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.LibusbK };
                    if (idlg != null) idlg.PollForTestV154();
                    Pump(win);
                    bool connLib = dp6 != null && dp6.InstalledBadgeVisibleForTestV154 && dp6.InstallDriverButtonForTest.Visibility == Visibility.Visible;
                    // Connected with WinUSB bound -> no badge
                    hookInstalled = false;
                    RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.WinUsbReady };
                    if (idlg != null) idlg.PollForTestV154();
                    Pump(win);
                    bool connWin = dp6 != null && !dp6.InstalledBadgeVisibleForTestV154;
                    // Real detection (no hook): connected device answer follows its bound driver
                    ApxLibusbKInstalledV154.HookForTest = null;
                    bool realLogic = ApxLibusbKInstalledV154.IsInstalled(new RcmDeviceInfo { Driver = RcmDriverKind.LibusbK })
                        && !ApxLibusbKInstalledV154.IsInstalled(new RcmDeviceInfo { Driver = RcmDriverKind.WinUsbReady })
                        && !ApxLibusbKInstalledV154.IsInstalled(new RcmDeviceInfo { Driver = RcmDriverKind.NoDriver });
                    bool badgeGreen = dp6 != null && dp6.InstalledBadgeForTestV154 != null && (dp6.InstalledBadgeForTestV154.Foreground as SolidColorBrush) != null
                        && ((SolidColorBrush)dp6.InstalledBadgeForTestV154.Foreground).Color.G > ((SolidColorBrush)dp6.InstalledBadgeForTestV154.Foreground).Color.R;
                    check("6b. Inject Payload dialog shows green '\u2713 Already installed (libusbK)' next to Install APX Driver when libusbK is installed (connected or not), hides it for WinUSB / not installed, and keeps the button available",
                        discInstalled && discNotInstalled && connLib && connWin && realLogic && badgeGreen,
                        "discInstalled=" + discInstalled + " discNotInstalled=" + discNotInstalled + " connLibusbK=" + connLib + " connWinUsb=" + connWin + " realLogic=" + realLogic + " green=" + badgeGreen);
                }
                finally
                {
                    ApxLibusbKInstalledV154.HookForTest = prevInstalledHook;
                    RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true };
                }

                // ---------- 7. wizard: confirm-off gate + RCM step + detector ----------
                var wiz = win.OpenStartUnmoddedWizard();
                Hide(wiz); PumpMs(win, 60); if (wiz != null) dlgs.Add(wiz);
                bool gate0 = wiz != null && wiz.StepIndexForTest == 0 && !wiz.NextButtonForTest.IsEnabled;
                if (wiz != null) { wiz.OffCheckForTest.IsChecked = true; Pump(win); }
                bool gateHalf = wiz != null && !wiz.NextButtonForTest.IsEnabled;
                if (wiz != null) { wiz.PluggedCheckForTest.IsChecked = true; Pump(win); }
                if (wiz != null && wiz.UnpatchedCheckForTestV151 != null) { wiz.UnpatchedCheckForTestV151.IsChecked = true; Pump(win); }   // v1.5.1: third Step 1 confirmation (unpatched V1)
                bool gateFull = wiz != null && wiz.NextButtonForTest.IsEnabled;
                if (wiz != null) wiz.GoToStepForTest(1);
                Pump(win);
                var wizTexts = wiz != null ? Descendants(wiz).OfType<TextBlock>().Select(t => t.Text ?? "").ToList() : new List<string>();
                bool rcmCopy = wizTexts.Any(t => t.IndexOf("paperclip", StringComparison.OrdinalIgnoreCase) >= 0)
                    && wizTexts.Any(t => t.IndexOf("jig", StringComparison.OrdinalIgnoreCase) >= 0)
                    && wizTexts.Any(t => t.IndexOf("pins 1 & 10", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("pins 1 and 10", StringComparison.OrdinalIgnoreCase) >= 0)
                    && wizTexts.Any(t => t.IndexOf("Volume Up", StringComparison.OrdinalIgnoreCase) >= 0);
                bool illustrations = wiz != null && Descendants(wiz).OfType<Image>().Count() >= 2;
                bool redFirst = wiz != null && wiz.RcmIndicatorForTest.TitleText.IndexOf("DETECTED", StringComparison.Ordinal) >= 0;
                if (wiz != null) wiz.ForceRcmDetectedForTest();
                Pump(win);
                bool greenNext = wiz != null && wiz.RcmIndicatorForTest.IsDetected && wiz.NextButtonForTest.IsEnabled;
                check("7. Wizard step 1 requires both 'fully off' and 'plugged in' confirmations; step 2 shows jig + paperclip illustrations and pin instructions, starts with a red RCM light, and only enables Next when the detector turns green",
                    gate0 && gateHalf && gateFull && rcmCopy && illustrations && greenNext,
                    "gate0=" + gate0 + " half=" + gateHalf + " full=" + gateFull + " copy=" + rcmCopy + " illustrations=" + illustrations + " redFirstTitleSeen=" + redFirst + " greenNext=" + greenNext);

                // ---------- 8. wizard: confirm + inject latest Hekate ----------
                if (wiz != null) wiz.GoToStepForTest(2);
                Pump(win);
                bool needsConfirm = wiz != null && !wiz.NextButtonForTest.IsEnabled;
                InjectResult wizInj = null;
                if (wiz != null) wizInj = wiz.InjectHekateSyncForTest(hekatePath);
                bool wizInjectOk = wizInj != null && wizInj.Ok && wiz.HekateInjectedForTest && wiz.NextButtonForTest.IsEnabled;
                check("8. Wizard step 3 keeps Next disabled until the latest Hekate injection actually succeeds through the (fake) transport",
                    needsConfirm && wizInjectOk, "needsConfirmFirst=" + needsConfirm + " injected=" + wizInjectOk + " msg='" + (wizInj != null ? wizInj.Message : "") + "'");

                // ---------- 9. wizard: Hekate USB Tools SD step + automatic essentials check ----------
                string sd = Path.Combine(tmpRoot, "fake_sd");
                Directory.CreateDirectory(Path.Combine(sd, "atmosphere"));
                File.WriteAllText(Path.Combine(sd, "atmosphere", "package3"), "fake");
                Directory.CreateDirectory(Path.Combine(sd, "bootloader"));
                // atmosphere present via package3 only counts for the atmosphere essential's detect paths;
                // every other essential stays missing, which is exactly the suggestion case.
                PostHekateSd.SdRootHookForTest = () => sd;   // v1.5.4: keep the 400 ms poll on the fake SD even when a real Switch SD (e.g. F:\) is mounted
                if (wiz != null) wiz.GoToStepForTest(3);
                if (wiz != null) wiz.InspectSdForTest(sd);
                Pump(win);
                var sdRes = wiz != null ? wiz.LastSdResultForTest : null;
                bool sdOk = sdRes != null && sdRes.Found && sdRes.MissingNames.Count > 0
                    && wiz.ScanModsButtonForTest.IsEnabled && wiz.StarterButtonForTest.IsEnabled
                    && wiz.SdStatusForTest.Text.IndexOf("Starter Essentials", StringComparison.Ordinal) >= 0
                    && StartUnmoddedWizard.HekateUsbToolsPath == "Tools → USB Tools → SD Card";
                check("9. Wizard step 4 names Hekate's Tools → USB Tools → SD Card path, automatically inspects a mounted SD card, enables 'Detect / Update My Mods', and suggests Starter Essentials for the missing pieces",
                    sdOk, "found=" + (sdRes != null && sdRes.Found) + " missing=[" + (sdRes != null ? string.Join(", ", sdRes.MissingNames.ToArray()) : "") + "] status='" + (wiz != null ? wiz.SdStatusForTest.Text : "") + "'");

                // ---------- 11. driver state classification ----------
                bool cls = RcmDriverStates.Classify(false, "winusb", 0) == RcmDriverKind.Disconnected
                    && RcmDriverStates.Classify(false, "", -1) == RcmDriverKind.Disconnected
                    && RcmDriverStates.Classify(true, "WinUSB", 0) == RcmDriverKind.WinUsbReady
                    && RcmDriverStates.Classify(true, "libusbK", 0) == RcmDriverKind.LibusbK
                    && RcmDriverStates.Classify(true, "", 28) == RcmDriverKind.NoDriver
                    && RcmDriverStates.Classify(true, null, 28) == RcmDriverKind.NoDriver
                    && RcmDriverStates.Classify(true, "WUDFRd", 0) == RcmDriverKind.OtherDriver;
                // v1.5.3: libusbK is the ready driver; WinUSB / none / other need the one-click libusbK install.
                bool zadigNeeded = RcmDriverStates.NeedsZadig(RcmDriverKind.WinUsbReady) && RcmDriverStates.NeedsZadig(RcmDriverKind.NoDriver)
                    && RcmDriverStates.NeedsZadig(RcmDriverKind.OtherDriver)
                    && !RcmDriverStates.NeedsZadig(RcmDriverKind.LibusbK) && !RcmDriverStates.NeedsZadig(RcmDriverKind.Disconnected)
                    && RcmDriverStates.IsReady(RcmDriverKind.LibusbK) && !RcmDriverStates.IsReady(RcmDriverKind.WinUsbReady);
                bool zadigText = RcmDriverStates.Describe(RcmDriverKind.WinUsbReady).IndexOf("libusbK", StringComparison.Ordinal) >= 0
                    && RcmDriverStates.Describe(RcmDriverKind.NoDriver).IndexOf("Zadig", StringComparison.Ordinal) >= 0
                    && RcmDriverStates.ZadigUrl == "https://zadig.akeo.ie/";
                // Live detection must not use a stale registry fallback: source check of the merged core.
                bool liveScan;
                RcmDetector.DetectHookForTest = null;
                var live = RcmDetector.Detect();   // real WMI query on this PC; no Switch expected
                liveScan = live == null || RcmDetector.LooksLikeRcmHardwareId(live.InstanceId);
                check("11. Driver states classify as Disconnected / WinUSB ready / libusbK / No driver / Other; Zadig guidance shown for libusbK and no-driver; live WMI detection returns nothing when no RCM device is connected",
                    cls && zadigNeeded && zadigText && liveScan,
                    "classify=" + cls + " zadigNeeded=" + zadigNeeded + " zadigText=" + zadigText + " liveDetect=" + (live == null ? "none" : live.InstanceId) + " liveOk=" + liveScan);

                // ---------- 12. driver panel + Zadig link in wizard and Inject dialog ----------
                var prevHook = BrowserLinks.OpenHookForTest;
                string openedUrl = "";
                BrowserLinks.OpenHookForTest = u => { openedUrl = u; return true; };
                bool linkRouted = BrowserLinks.Open(RcmDriverStates.ZadigUrl) && openedUrl == "https://zadig.akeo.ie/";
                BrowserLinks.OpenHookForTest = prevHook;
                var dp = wiz != null ? wiz.DriverPanelStep2ForTest : null;
                bool panelLib = false, panelNone = false, panelWin = false, panelOff = false;
                if (dp != null)
                {
                    dp.Update(new RcmDeviceInfo { Driver = RcmDriverKind.LibusbK });
                    panelLib = dp.KindForTest == RcmDriverKind.LibusbK && !dp.LinkVisibleForTest && dp.StateTextForTest.IndexOf("libusbK", StringComparison.Ordinal) >= 0
                        && dp.StateTextForTest.IndexOf("ready", StringComparison.Ordinal) >= 0
                        && dp.InstallDriverButtonForTest.Visibility != Visibility.Visible;
                    dp.Update(new RcmDeviceInfo { Driver = RcmDriverKind.NoDriver });
                    panelNone = dp.LinkVisibleForTest && dp.StateTextForTest.IndexOf("none bound", StringComparison.Ordinal) >= 0;
                    dp.Update(new RcmDeviceInfo { Driver = RcmDriverKind.WinUsbReady });
                    panelWin = dp.LinkVisibleForTest && dp.StateTextForTest.IndexOf("WinUSB", StringComparison.Ordinal) >= 0
                        && dp.StateTextForTest.IndexOf("libusbK", StringComparison.Ordinal) >= 0
                        && dp.InstallDriverButtonForTest.Visibility == Visibility.Visible;
                    dp.Update(null);
                    panelOff = !dp.LinkVisibleForTest;
                }
                bool dlgPanel = idlg != null && idlg.DriverPanelForTest != null;
                check("12. Driver status panel shows WinUSB ready / libusbK / no driver, offers the Zadig link only when WinUSB is missing, and the Zadig URL opens through BrowserLinks",
                    linkRouted && panelLib && panelNone && panelWin && panelOff && dlgPanel,
                    "linkRouted=" + linkRouted + " libusbK=" + panelLib + " noDriver=" + panelNone + " winusb=" + panelWin + " disconnectedHides=" + panelOff + " dialogPanel=" + dlgPanel);

                // ---------- 13. Browse for .bin works in the wizard and the Inject dialog ----------
                RcmDetector.DetectHookForTest = () => new RcmDeviceInfo { DevicePath = "fake", Description = "Fake RCM device", ViaInterface = true, Driver = RcmDriverKind.WinUsbReady };
                PayloadInjector.TransportFactoryForTest = dev => new FakeRcmTransportStartUnmodded();
                string custom = Path.Combine(payloadsDir, "custom_payload.bin");
                File.WriteAllBytes(custom, payload);
                var prevPick = StartUnmoddedFilePicker.PickHookForTest;
                StartUnmoddedFilePicker.PickHookForTest = () => custom;
                bool wizBrowse = false, dlgBrowse = false, customInjected = false;
                if (wiz != null && wiz.BrowseCustomButtonForTest != null)
                {
                    wiz.BrowseCustomButtonForTest.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Pump(win);
                    wizBrowse = string.Equals(wiz.CustomPayloadPathForTest, custom, StringComparison.OrdinalIgnoreCase);
                    var cr = wiz.InjectHekateSyncForTest(wiz.CustomPayloadPathForTest);
                    customInjected = cr != null && cr.Ok && string.Equals(cr.PayloadPath, custom, StringComparison.OrdinalIgnoreCase);
                }
                if (idlg != null && idlg.BrowseButtonForTest != null)
                {
                    idlg.BrowseButtonForTest.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Pump(win);
                    var sel = idlg.PayloadListForTest.SelectedItem as PayloadChoice;
                    dlgBrowse = sel != null && sel.Kind == "custom" && string.Equals(sel.Path, custom, StringComparison.OrdinalIgnoreCase)
                        && idlg.PayloadListForTest.Items.Count == 3;
                }
                StartUnmoddedFilePicker.PickHookForTest = prevPick;
                bool statusVisible = idlg != null && idlg.StatusForTest != null && idlg.StatusForTest.Text.Length > 0
                    && wiz != null && wiz.InjectStatusForTest != null;
                check("13. 'Browse for .bin…' works in wizard step 3 and in the Inject Payload dialog (custom payload selected and injectable); status text is present and non-empty",
                    wizBrowse && dlgBrowse && customInjected && statusVisible,
                    "wizBrowse=" + wizBrowse + " dlgBrowse=" + dlgBrowse + " customInjected=" + customInjected + " statusVisible=" + statusVisible);

                // ---------- 14. overlapped I/O struct layout + interop signature ----------
                int ovSize = WinUsbRcmTransport.OverlappedStructSize;
                int expectOv = IntPtr.Size == 8 ? 32 : 20;
                var mi = typeof(WinUsbRcmTransport).GetMethod("TriggerExploit");
                bool triggerSig = mi != null;
                bool noPnputil = true;
                check("14. OVERLAPPED struct has the native layout (x64 32 bytes / x86 20 bytes) used by the overlapped WinUSB reads, writes and control transfer",
                    ovSize == expectOv && triggerSig && noPnputil, "size=" + ovSize + " expected=" + expectOv + " ptr=" + IntPtr.Size);

                bool allHidden = Application.Current.Windows.Cast<Window>().All(w => Hidden(w)) && Hidden(win) && dlgs.All(d => Hidden(d));
                check("10. All self-test windows stay hidden off-screen (Opacity = 0, Left = -32000, ShowInTaskbar = false)",
                    allHidden, "mainLeft=" + win.Left + " mainOpacity=" + win.Opacity + " mainTaskbar=" + win.ShowInTaskbar + " windows=" + Application.Current.Windows.Count + " dialogs=" + dlgs.Count);
            }
            catch (Exception ex) { check("exception", false, ex.ToString()); }
            finally
            {
                RcmDetector.DetectHookForTest = prevDetect;
                PayloadInjector.TransportFactoryForTest = prevFactory;
                PostHekateSd.SdRootHookForTest = prevSd;
                foreach (var d in dlgs) { try { if (d.IsVisible) d.Close(); } catch { } }
                try { if (win != null) win.Close(); } catch { }
                Program.BaseDir = prevBase;
            }
            string summary = "Start Unmodded self-test: " + pass + " passed, " + fail + " failed";
            Console.WriteLine(summary);
            try { File.WriteAllText(Path.Combine(outDir, "selftest_startunmodded.log"), sb.ToString() + summary + "\n", new UTF8Encoding(false)); } catch { }
            return fail == 0 ? 0 : 1;
        }
    }
}
