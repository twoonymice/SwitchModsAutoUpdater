// v1.3.10: linking a GameBanana mod reloads only that one row in place instead of re-scanning the whole page.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public partial class MainWindow
    {
        // Test hooks
        public static int FullScanInvocationsForTest = 0;
        public static Func<string, GbModProfile> SingleRowProfileHookForTest = null;
        public int SingleRowReloadsForTest = 0;

        public void ReloadLinkedGameBananaRowForTest(ComponentRow r) { ReloadLinkedGameBananaRow(r); }

        void ReloadLinkedGameBananaRow(ComponentRow row)
        {
            if (row == null) return;
            SingleRowReloadsForTest++;
            string folder = GbLinkHelper.FolderOf(row);
            GbModMapping mapping = null;
            try
            {
                var map = GameBananaClient.LoadMappings();
                if (!string.IsNullOrEmpty(folder)) map.TryGetValue(folder, out mapping);
            }
            catch { }
            string id = mapping != null && !string.IsNullOrEmpty(mapping.ModId) ? mapping.ModId : (row.GameBananaId ?? "");
            if (id.Length == 0)
            {
                AppendLog("No GameBanana link saved for " + row.Component + ".");
                return;
            }

            // Immediate in-place update from what we already know (no scan, no other rows touched).
            row.GameBananaId = id;
            if (mapping != null && !string.IsNullOrEmpty(mapping.Url)) row.GameBananaUrl = mapping.Url;
            else if (string.IsNullOrEmpty(row.GameBananaUrl)) row.GameBananaUrl = "https://gamebanana.com/mods/" + id;
            row.Latest = "Checking…";
            row.Status = "Checking…";
            row.StatusKind = "checking";
            row.Compat = "GameBanana #" + id + (mapping != null && !string.IsNullOrEmpty(mapping.Name) ? " — " + mapping.Name : "");
            row.LatestTip = row.GameBananaUrl;
            row.RaiseBrowserLinkChanged();   // v1.4.18: show the open-in-browser icon immediately after linking
            UpdateSummary();
            UpdatePushButton();
            string linkedName = mapping != null && !string.IsNullOrEmpty(mapping.Name) ? mapping.Name : row.Component;
            SetRowStatusMessage("Linked " + row.Component + " to GameBanana #" + id + " — checking latest version…");
                    if (SingleRowProfileHookForTest == null) ProfileSync.SyncAsync(OpenSwitchFunc(), new List<ComponentRow>(switchRows), new List<ComponentRow>(smashRows), lastFtpEndpoint);

            var mapRef = mapping;
            var t = new Thread(() =>
            {
                GbModProfile prof = null;
                try { prof = SingleRowProfileHookForTest != null ? SingleRowProfileHookForTest(id) : GameBananaClient.FetchProfile(id, false); }
                catch { prof = null; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    string instDisp, latDisp, stText, stKind;
                    GameBananaClient.EvaluateStatus(prof, row.GbInfoToml, mapRef, out instDisp, out latDisp, out stText, out stKind);
                    if (!string.IsNullOrEmpty(instDisp) && instDisp != "Installed") row.Installed = instDisp;
                    row.Latest = prof != null ? latDisp : ("GameBanana #" + id);
                    row.Status = prof != null ? stText : "Up to date (GameBanana)";   // v1.4.12: linked -> Up to date when no newer update is known
                    row.StatusKind = prof != null ? stKind : "ok";
                    if (prof != null)
                    {
                        if (!string.IsNullOrEmpty(prof.ProfileUrl)) row.GameBananaUrl = prof.ProfileUrl;
                        row.Compat = "GameBanana: " + prof.Name + " (#" + prof.ModId + ")";
                    }
                    LinkedStatusRule.ApplyToRow(row);   // v1.4.12
                    if (row.Status == "Installed" && !string.IsNullOrEmpty(row.GameBananaId)) { row.Status = "Up to date (GameBanana)"; row.StatusKind = "ok"; }
                    SourceMissingV2219.ApplyAfterUpdateCheck(row, id, prof, mapRef);   // v2.2.19 (also Smash plugins linked to GameBanana)
                    row.RaiseToggleChanged();
                    row.RaiseBrowserLinkChanged();   // v1.4.18
                    UpdateSummary();
                    UpdatePushButton();
                    string nm = prof != null && !string.IsNullOrEmpty(prof.Name) ? prof.Name : linkedName;
                    SetRowStatusMessage("Linked " + row.Component + " to GameBanana #" + id + (nm != row.Component ? " (" + nm + ")" : "") + " — " + row.Status + ".");
                    AppendLog("Linked " + row.Component + " to GameBanana #" + id + " — single row updated in place (" + row.Status + "), no full rescan.");
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        void SetRowStatusMessage(string msg)
        {
            if (busyText == null) return;
            busyText.Text = msg;
            busyText.Foreground = Green;
            SyncHeaderStatusTipV1437();   // v1.4.37
        }
    }
}
