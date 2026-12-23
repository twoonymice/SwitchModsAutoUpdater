// v1.6.6: Guided Create emuMMC Walkthrough dialog (launched from Settings -> SD Card Management and SD Health Check).
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        public Window LastEmuMmcWalkthroughForTestV166;

        public Window BuildCreateEmuMmcWalkthroughV166()
        {
            DockPanel body;
            var win = ToolShellV1514("Create emuMMC Walkthrough", 780, 580, out body);
            win.Tag = "CreateEmuMmcWalkthroughV166";
            LastEmuMmcWalkthroughForTestV166 = win;

            var status = ToolTextV1514("Follow the steps in order. Always back up your SD card to your PC before partitioning.", 12, Brushes.LightGray);
            status.Tag = "EmuMmcWalkthroughStatusV166";
            DockPanel.SetDock(status, Dock.Bottom);
            body.Children.Add(status);

            var btns = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) };
            DockPanel.SetDock(btns, Dock.Bottom);
            body.Children.Add(btns);

            var injectHekateBtn = ToolBtnV1514("Inject Hekate (Standard)", () =>
            {
                status.Text = "Triggering Inject Hekate (Standard)…";
                try
                {
                    if (!Program.SelfTestRunV1422) StartStandardHekateInjectV164();
                    else status.Text = "Self-test: Inject Hekate (Standard) ready.";
                }
                catch (Exception ex) { status.Text = "Inject Hekate failed: " + ex.Message; }
            });
            injectHekateBtn.Tag = "EmuMmcInjectHekateBtnV166";
            injectHekateBtn.Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
            injectHekateBtn.Foreground = Brushes.White;
            injectHekateBtn.FontWeight = FontWeights.Bold;
            btns.Children.Add(injectHekateBtn);

            var verifyBtn = ToolBtnV1514("Verify emuMMC Config on SD", () =>
            {
                string root = ToolSdRootV1514();
                if (root.Length == 0 || !Directory.Exists(root))
                {
                    status.Text = "No Switch SD card connected right now. Connect via Hekate USB Tools or a card reader to verify.";
                    return;
                }
                string ini = Path.Combine(root, "emuMMC", "emummc.ini");
                if (File.Exists(ini))
                {
                    string txt = "";
                    try { txt = File.ReadAllText(ini); } catch { }
                    bool enabled = txt.IndexOf("enabled=1", StringComparison.OrdinalIgnoreCase) >= 0;
                    status.Text = enabled
                        ? "✓ emuMMC/emummc.ini found and enabled (enabled=1)!"
                        : "⚠ emuMMC/emummc.ini found, but enabled=1 was not detected. Open Hekate → emuMMC → Change emuMMC.";
                }
                else
                {
                    status.Text = "✗ emuMMC/emummc.ini not found on " + root + " yet. Complete Steps 1–5 first.";
                }
            });
            verifyBtn.Tag = "EmuMmcVerifyBtnV166";
            btns.Children.Add(verifyBtn);

            var closeBtn = ToolBtnV1514("Close", () => win.Close());
            btns.Children.Add(closeBtn);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var sp = new StackPanel();

            // Warning banner
            var warnBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x1E, 0x1E)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0x6C, 0x75)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };
            warnBorder.Child = new TextBlock
            {
                Text = "⚠ IMPORTANT: Partitioning your SD card in Hekate FORMATS the SD card and erases everything on it! Back up ALL files from your SD card to your PC before starting.",
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0xD6)),
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap
            };
            sp.Children.Add(warnBorder);

            Action<string, string> addStep = (title, detail) =>
            {
                var card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2C)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x32, 0x38, 0x48)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                var cs = new StackPanel();
                cs.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
                cs.Children.Add(new TextBlock { Text = detail, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xCE, 0xDC)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                card.Child = cs;
                sp.Children.Add(card);
            };

            addStep("Step 1 — Back up your SD card to your PC",
                "Copy every folder on your Switch SD card (Nintendo, atmosphere, bootloader, switch, ultimate, config, etc.) to a safe backup folder on your PC. Verify the copy finished before continuing.");
            addStep("Step 2 — Boot into Hekate",
                "Put your Switch into RCM mode and click 'Inject Hekate (Standard)' below (or boot Hekate from your RCM dongle / modchip).");
            addStep("Step 3 — Partition the SD Card in Hekate",
                "In Hekate, tap:  Tools → Partition SD Card → drag the 'emuMMC (RAW)' slider to 29 FULL (or 58 FULL on Switch OLED) → Next Step → Start. Wait for formatting to finish, then tap OK.");
            addStep("Step 4 — Create the emuMMC",
                "Return to the Hekate Home screen and tap:  emuMMC → Create emuMMC → SD Partition → Part 1. Wait 10–20 minutes for the NAND copy to complete, then tap Close.");
            addStep("Step 5 — Restore your backed-up SD files",
                "In Hekate tap Tools → USB Tools → SD Card (or plug the SD card into your PC) and copy your backed-up folders back onto the FAT32 partition. Do NOT overwrite the new emuMMC folder.");
            addStep("Step 6 — Verify emuMMC configuration",
                "Confirm emuMMC/emummc.ini exists with enabled=1 (click 'Verify emuMMC Config on SD' below). You can also run Tools → Power-User & Diagnostics → emuMMC exosphere.ini & DNS MITM Auditor.");

            scroll.Content = sp;
            body.Children.Add(scroll);
            return win;
        }
    }
}
