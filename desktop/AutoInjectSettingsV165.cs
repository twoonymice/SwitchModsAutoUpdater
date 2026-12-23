// v1.6.5: "Auto-inject when RCM is detected" + saved payload + "Choose Auto-Inject Payload…" inside the Settings dialog,
// so the setting stays reachable while the Switch is connected (offline RCM panel hidden). Backed by the same
// auto_inject_rcm.json and kept in live sync with the offline RCM panel row in both directions.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class AutoInjectSyncV165
    {
        public static event Action Changed;
        public static int NotifyCountForTest;
        internal static void Raise()
        {
            NotifyCountForTest++;
            var h = Changed;
            if (h != null) { try { h(); } catch { } }
        }
    }


    public partial class MainWindow
    {
        bool autoInjectSyncHookedV165;
        bool autoInjectSyncingV165;

        internal void HookAutoInjectSyncV165()
        {
            if (autoInjectSyncHookedV165) return;
            autoInjectSyncHookedV165 = true;
            AutoInjectSyncV165.Changed += SyncAutoInjectFromStoreV165;
            Closed += (s, e) => { try { AutoInjectSyncV165.Changed -= SyncAutoInjectFromStoreV165; } catch { } };
        }

        // Settings (or anything else) changed auto_inject_rcm.json -> mirror it on the offline RCM panel row.
        void SyncAutoInjectFromStoreV165()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(SyncAutoInjectFromStoreV165)); return; }
            if (autoInjectSyncingV165) return;
            autoInjectSyncingV165 = true;
            try
            {
                bool en = AutoInjectSettingV159.Load();
                autoInjectEnabledV159 = en;
                if (autoInjectCheckV159 != null && (autoInjectCheckV159.IsChecked == true) != en) autoInjectCheckV159.IsChecked = en;
                RefreshAutoInjectPayloadLabelV162();
            }
            finally { autoInjectSyncingV165 = false; }
        }
    }

    public partial class SettingsWindow
    {
        CheckBox settingsAutoInjectCheckV165;
        TextBlock settingsAutoInjectLabelV165;
        Button settingsAutoInjectChooseV165;
        ContextMenu settingsAutoInjectMenuV165;
        bool settingsAutoInjectSyncingV165;

        public CheckBox AutoInjectCheckForTestV165 { get { return settingsAutoInjectCheckV165; } }
        public TextBlock AutoInjectLabelForTestV165 { get { return settingsAutoInjectLabelV165; } }
        public Button AutoInjectChooseForTestV165 { get { return settingsAutoInjectChooseV165; } }
        public ContextMenu AutoInjectMenuForTestV165 { get { return settingsAutoInjectMenuV165; } }

        internal void AddAutoInjectSettingsV165(Panel sp)
        {
            sp.Children.Add(new TextBlock { Text = "RCM auto-inject", FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Fg, Margin = new Thickness(0, 16, 0, 0) });
            sp.Children.Add(new TextBlock { Text = "Same setting as the offline RCM panel. Changes here apply immediately and stay in sync with that panel.", Foreground = Muted, Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0), Tag = "SettingsAutoInjectRowV165" };
            settingsAutoInjectCheckV165 = new CheckBox
            {
                Content = "Auto-inject when RCM is detected",
                Foreground = Fg,
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = AutoInjectSettingV159.Load(),
                Tag = "SettingsAutoInjectCheckV165",
                ToolTip = "When enabled, the configured auto-inject payload (Hekate USB Tools by default, same as Inject Hekate USB SD Tool) is sent once each time a Switch freshly enters RCM with libusbK ready."
            };
            settingsAutoInjectCheckV165.Checked += (s, e) => OnSettingsAutoInjectToggledV165(true);
            settingsAutoInjectCheckV165.Unchecked += (s, e) => OnSettingsAutoInjectToggledV165(false);
            row.Children.Add(settingsAutoInjectCheckV165);
            settingsAutoInjectLabelV165 = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0), Tag = "SettingsAutoInjectPayloadLabelV165" };
            row.Children.Add(settingsAutoInjectLabelV165);
            settingsAutoInjectChooseV165 = new Button { Content = "Choose Auto-Inject Payload\u2026", FontSize = 12, Padding = new Thickness(8, 2, 8, 2), Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Tag = "SettingsAutoInjectChooseV165", ToolTip = "Pick which payload is auto-injected when RCM is detected: Hekate USB Tools, Hekate (Standard) or a custom .bin." };
            settingsAutoInjectChooseV165.Click += (s, e) => ShowSettingsAutoInjectMenuV165();
            row.Children.Add(settingsAutoInjectChooseV165);
            sp.Children.Add(row);
            RefreshSettingsAutoInjectV165();
            AutoInjectSyncV165.Changed += RefreshSettingsAutoInjectV165;
            Closed += (s, e) => { try { AutoInjectSyncV165.Changed -= RefreshSettingsAutoInjectV165; } catch { } };
        }

        void OnSettingsAutoInjectToggledV165(bool on)
        {
            if (settingsAutoInjectSyncingV165) return;
            AutoInjectSettingV159.Save(on);
            AutoInjectSyncV165.Raise();
        }

        internal void RefreshSettingsAutoInjectV165()
        {
            if (settingsAutoInjectCheckV165 == null) return;
            settingsAutoInjectSyncingV165 = true;
            try
            {
                bool en = AutoInjectSettingV159.Load();
                if ((settingsAutoInjectCheckV165.IsChecked == true) != en) settingsAutoInjectCheckV165.IsChecked = en;
                string mode = AutoInjectSettingV159.LoadMode(), custom = AutoInjectSettingV159.LoadCustomPath();
                settingsAutoInjectLabelV165.Text = "Payload: " + AutoInjectPayloadV162.DisplayName(mode, custom);
                bool missing = mode == AutoInjectPayloadV162.Custom && (string.IsNullOrEmpty(custom) || !System.IO.File.Exists(custom));
                settingsAutoInjectLabelV165.Foreground = missing ? new SolidColorBrush(Color.FromRgb(0xE0, 0x6C, 0x75)) : new SolidColorBrush(Color.FromRgb(0x3D, 0xD6, 0x8C));
                settingsAutoInjectLabelV165.ToolTip = mode == AutoInjectPayloadV162.Custom && !string.IsNullOrEmpty(custom) ? custom : "Payload sent automatically when RCM is detected (when auto-inject is checked).";
            }
            finally { settingsAutoInjectSyncingV165 = false; }
        }

        void SetSettingsAutoInjectPayloadV165(string mode, string custom)
        {
            AutoInjectSettingV159.SavePayload(mode, custom ?? AutoInjectSettingV159.LoadCustomPath());
            AutoInjectSyncV165.Raise();
            RefreshSettingsAutoInjectV165();
        }

        void ShowSettingsAutoInjectMenuV165()
        {
            var menu = new ContextMenu { PlacementTarget = settingsAutoInjectChooseV165, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            string cur = AutoInjectSettingV159.LoadMode();
            var a = new MenuItem { Header = "Hekate USB Tools", IsCheckable = true, IsChecked = cur == AutoInjectPayloadV162.UsbTools, ToolTip = "Latest Hekate with the Hekate UMS SD-Card patch (same as Inject Hekate USB SD Tool)." };
            a.Click += (s, e) => SetSettingsAutoInjectPayloadV165(AutoInjectPayloadV162.UsbTools, null);
            var b = new MenuItem { Header = "Hekate (Standard)", IsCheckable = true, IsChecked = cur == AutoInjectPayloadV162.Hekate, ToolTip = "Latest Hekate, unpatched." };
            b.Click += (s, e) => SetSettingsAutoInjectPayloadV165(AutoInjectPayloadV162.Hekate, null);
            var c = new MenuItem { Header = "Custom .bin payload\u2026", IsCheckable = true, IsChecked = cur == AutoInjectPayloadV162.Custom, ToolTip = "Inject a chosen .bin file raw (never patched)." };
            c.Click += (s, e) => ChooseSettingsCustomAutoInjectV165();
            menu.Items.Add(a); menu.Items.Add(b); menu.Items.Add(c);
            if (Program.SelfTestRunV1422) { settingsAutoInjectMenuV165 = menu; return; }
            menu.IsOpen = true;
        }

        void ChooseSettingsCustomAutoInjectV165()
        {
            string picked = "";
            if (AutoInjectPayloadV162.CustomPickerHookForTest != null) picked = AutoInjectPayloadV162.CustomPickerHookForTest() ?? "";
            else
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose the custom payload .bin to auto-inject", Filter = "Payload files (*.bin)|*.bin|All files (*.*)|*.*", CheckFileExists = true };
                string cur = AutoInjectSettingV159.LoadCustomPath();
                try { if (!string.IsNullOrEmpty(cur) && System.IO.File.Exists(cur)) dlg.InitialDirectory = System.IO.Path.GetDirectoryName(cur); } catch { }
                if (dlg.ShowDialog() == true) picked = dlg.FileName;
            }
            if (picked.Length == 0) return;
            SetSettingsAutoInjectPayloadV165(AutoInjectPayloadV162.Custom, picked);
        }
    }
}
